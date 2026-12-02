'use strict';

// Expose named native operations from the host, never a generic IPC sender.
const nativeWindow = window.__TAURI__?.window?.getCurrentWindow?.();
const electronWindow = window.piclingo;
const windowApi = nativeWindow || electronWindow;
const notifyWindow = message => window.dispatchEvent(new CustomEvent('piclingo:notice', { detail: { message } }));
const materialNames = { acrylic: 'Windows Acrylic · Live Desktop Blur', vibrancy: 'macOS Vibrancy · System Frosted Glass', fallback: 'Fallback Backdrop · Translucent Light Gradient' };
function applyAppearance(appearance) {
  const mode = ['acrylic', 'vibrancy'].includes(appearance?.mode) ? appearance.mode : 'fallback';
  document.documentElement.dataset.nativeMaterial = mode;
  document.documentElement.dataset.highContrast = String(Boolean(appearance?.highContrast));
  document.getElementById('transparent-switch').checked = mode !== 'fallback';
  document.getElementById('material-description').textContent = materialNames[mode];
  const reasons = { 'transparency-disabled': 'System transparency is turned off; enable it to use native backdrop materials.', 'high-contrast': 'High contrast mode is active; background and text contrast have been enhanced automatically.', 'user-disabled': 'Native translucent material is turned off; using fallback backdrop.', 'windows-build-unsupported': 'This Windows version uses a translucent fallback backdrop.', 'native-material-failed': 'Native material could not be enabled; switched to fallback backdrop.' };
  document.getElementById('material-status').textContent = mode === 'fallback' ? (reasons[appearance?.reason] || 'Using fallback backdrop.') : 'Desktop backdrop is composited by the OS; the UI renders no wallpaper.';
  if (appearance?.highContrast) setVeil(94);
  document.getElementById('veil-range').disabled = Boolean(appearance?.highContrast);
}
function setVeil(percent) {
  const value = Math.min(94, Math.max(70, Number(percent) || 94));
  document.documentElement.style.setProperty('--window-veil-opacity', String(value / 100));
  document.getElementById('veil-range').value = value;
  document.getElementById('veil-output').value = `${value}%`;
}
applyAppearance(electronWindow?.appearance);
if (typeof electronWindow?.getAppearance === 'function') electronWindow.getAppearance().then(applyAppearance).catch(() => applyAppearance({ mode: 'fallback' }));
document.querySelector('[data-open="settings-dialog"]').addEventListener('click', () => {
  if (typeof electronWindow?.getAppearance === 'function') electronWindow.getAppearance().then(applyAppearance).catch(() => {});
});
if (typeof electronWindow?.onAppearanceChanged === 'function') {
  const unsubscribe = electronWindow.onAppearanceChanged(applyAppearance);
  if (typeof unsubscribe === 'function') window.addEventListener('beforeunload', unsubscribe, { once: true });
}
document.getElementById('veil-range').addEventListener('input', event => setVeil(event.target.value));
document.querySelectorAll('[data-readability]').forEach(button => button.addEventListener('click', () => setVeil({ light: 70, dark: 82, busy: 88 }[button.dataset.readability])));
function showMaximized(maximized) {
  const button = document.getElementById('maximize-button');
  button.setAttribute('aria-label', maximized ? 'Restore window' : 'Maximize'); button.title = maximized ? 'Restore' : 'Maximize';
  const icon = document.getElementById('maximize-icon'); icon.replaceChildren();
  const shape = document.createElementNS('http://www.w3.org/2000/svg', maximized ? 'path' : 'rect');
  if (maximized) shape.setAttribute('d', 'M9 8V5h10v10h-3M5 9h10v10H5Z');
  else { shape.setAttribute('x', '6'); shape.setAttribute('y', '6'); shape.setAttribute('width', '12'); shape.setAttribute('height', '12'); shape.setAttribute('rx', '.5'); }
  icon.append(shape);
}
async function refreshMaximized() { if (typeof windowApi?.isMaximized === 'function') showMaximized(await windowApi.isMaximized()); }
async function windowAction(action) {
  try {
    if (typeof windowApi?.[action] !== 'function') { notifyWindow('Window actions are only available in the desktop app.'); return; }
    await windowApi[action](); if (action === 'toggleMaximize') await refreshMaximized();
  } catch { notifyWindow('Window action could not be completed. Please try again.'); }
}
document.querySelectorAll('[data-window-action]').forEach(button => button.addEventListener('click', () => windowAction(button.dataset.windowAction)));
document.querySelector('.window-chrome').addEventListener('dblclick', event => { if (!event.target.closest('button, a, input, select')) windowAction('toggleMaximize'); });
if (nativeWindow) {
  document.querySelector('.window-chrome').addEventListener('mousedown', event => { if (event.button === 0 && event.detail === 1 && !event.target.closest('.window-controls')) nativeWindow.startDragging().catch(() => {}); });
  nativeWindow.onResized(() => refreshMaximized().catch(() => {})).then(unlisten => window.addEventListener('beforeunload', unlisten, { once: true })).catch(() => {});
} else if (typeof electronWindow?.onMaximizedChanged === 'function') {
  const unsubscribe = electronWindow.onMaximizedChanged(showMaximized);
  if (typeof unsubscribe === 'function') window.addEventListener('beforeunload', unsubscribe, { once: true });
}
refreshMaximized().catch(() => {});
const transparentSwitch = document.getElementById('transparent-switch');
transparentSwitch.disabled = typeof electronWindow?.setBackgroundMode !== 'function';
transparentSwitch.addEventListener('change', async () => {
  const mode = transparentSwitch.checked ? 'transparent' : 'fallback';
  const previous = document.documentElement.dataset.nativeMaterial; transparentSwitch.disabled = true;
  try {
    const appearance = await electronWindow.setBackgroundMode(mode);
    applyAppearance(appearance);
  } catch { transparentSwitch.checked = previous !== 'fallback'; notifyWindow('Unable to switch background mode in this window environment.'); }
  finally { transparentSwitch.disabled = false; }
});

// Initialize with the highest default opacity; the slider can still be adjusted within its original range.
setVeil(94);
