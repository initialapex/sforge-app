// @ts-check
// Chat panel page. For now a small test view that shows what the app sent through the bridge.
import { connect, t } from '../shared/bridge.js';

/** @param {string} id */
function element(id) {
  const found = document.getElementById(id);
  if (!found) {
    throw new Error(`missing #${id}`);
  }
  return found;
}

connect((init) => {
  element('title').textContent = t('web.bridgeTitle');
  element('received').textContent = t('web.received', Object.keys(init.strings).length, init.locale, init.theme);
  element('bridge-test').hidden = false;
});
