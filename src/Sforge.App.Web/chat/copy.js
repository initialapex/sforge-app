// @ts-check
// The copy buttons of the conversation. The app writes to the clipboard and says whether it worked, so a button
// never claims a copy that Windows refused (navigator.clipboard does).
import { send, t } from '../shared/bridge.js';
import { byId, create, createButton } from './dom.js';

/** @typedef {'code' | 'command' | 'argument' | 'output' | 'outputCut' | 'message' | 'wholeMessage' | 'error'} CopyWhat The end of the keys chat.copy.* and chat.copied.*. */

const COPIED_MS = 2000;

const stream = byId('stream');
const status = byId('copy-status');

/** @type {WeakMap<HTMLButtonElement, { text: string, copied: string }>} */
const contents = new WeakMap();

/** @type {Map<string, { button: HTMLButtonElement, copied: string }>} The copies without an answer yet, by id. */
const pending = new Map();
let lastId = 0;

// What the last answer shows: the check mark on a button, or the line under a block.
/** @type {HTMLButtonElement | null} */
let doneButton = null;
let doneTop = 0;
let doneTimer = 0;
/** @type {HTMLElement | null} */
let errorLine = null;

/**
 * A copy button without content yet: setCopy gives it its text and shows it. It belongs directly in the element of
 * its block, because the refusal shows after that element.
 * @param {string} dataId
 */
export function createCopyButton(dataId) {
  const button = createButton('', dataId, () => press(button), 'cp');
  button.hidden = true;
  button.append(
    createIcon('copy', 'M7 5.5h5A1.5 1.5 0 0 1 13.5 7v5a1.5 1.5 0 0 1-1.5 1.5H7A1.5 1.5 0 0 1 5.5 12V7A1.5 1.5 0 0 1 7 5.5zM10.5 5.5v-2a1 1 0 0 0-1-1h-6a1 1 0 0 0-1 1v6a1 1 0 0 0 1 1h2'),
    createIcon('ok', 'M3 8.5l3.5 3.5L13 4.5'));
  return button;
}

/**
 * A copy button with a text on it instead of the icon.
 * @param {string} dataId
 * @param {string} label
 * @param {string} text What it copies.
 * @param {string} copied What it says once that is on the clipboard.
 */
export function createCopyTextButton(dataId, label, text, copied) {
  const button = createButton(label, dataId, () => press(button));
  contents.set(button, { text, copied });
  return button;
}

/**
 * What the button copies and is called. Without a text there is nothing to copy and no button.
 * @param {HTMLButtonElement} button
 * @param {string | null | undefined} text The original text, which the page may show shortened.
 * @param {CopyWhat} what
 * @param {...string} args
 */
export function setCopy(button, text, what, ...args) {
  contents.set(button, { text: text ?? '', copied: t(`chat.copied.${what}`, ...args) });
  button.hidden = !text;
  button.ariaLabel = t(`chat.copy.${what}`, ...args);
  button.title = button.ariaLabel;
}

/**
 * The app's answer to a copy.
 * @param {string} id
 * @param {boolean} isCopied
 */
export function onCopyResult(id, isCopied) {
  const copy = pending.get(id);
  pending.delete(id);
  if (!copy) {
    return;
  }
  copy.button.ariaDisabled = null;
  // Its block may be gone by now: the conversation changed, or the answer grew.
  if (!copy.button.isConnected) {
    return;
  }
  clearCopyResult();
  if (isCopied) {
    showCopied(copy.button, copy.copied);
  } else {
    showRefused(copy.button);
  }
}

/** Takes away what the last copy showed. */
export function clearCopyResult() {
  clearTimeout(doneTimer);
  doneButton?.classList.remove('done');
  doneButton = null;
  errorLine?.remove();
  errorLine = null;
  status.classList.remove('shown');
  status.textContent = '';
}

/** @param {HTMLButtonElement} button */
function press(button) {
  const content = contents.get(button);
  if (!content || button.ariaDisabled === 'true') {
    return;
  }
  clearCopyResult();
  // Not disabled: that would take the focus away.
  button.ariaDisabled = 'true';
  const id = `copy-${++lastId}`;
  pending.set(id, { button, copied: content.copied });
  send({ type: 'copy', id, text: content.text });
}

/**
 * The check mark, and the text beside the button without moving the page: above it, or below when there is no room.
 * @param {HTMLButtonElement} button
 * @param {string} text
 */
function showCopied(button, text) {
  button.classList.add('done');
  status.textContent = text;
  status.classList.add('shown');
  const at = button.getBoundingClientRect();
  const { offsetWidth: width, offsetHeight: height } = status;
  const above = at.top - height - 2;
  status.style.top = `${above >= stream.getBoundingClientRect().top ? above : at.bottom + 2}px`;
  status.style.left = `${Math.max(8, Math.min(at.right, innerWidth - 8) - width)}px`;
  doneButton = button;
  doneTop = at.top;
  doneTimer = setTimeout(clearCopyResult, COPIED_MS);
}

/**
 * The line stays until the next copy. The status says it to a screen reader, so the line itself must not (the stream
 * is a log).
 * @param {HTMLButtonElement} button
 */
function showRefused(button) {
  const text = t('clipboard.failed');
  errorLine = create('p', { class: 'cperr', text, dataId: 'copy-error' });
  errorLine.ariaLive = 'off';
  button.parentElement?.after(errorLine);
  // The end of a long block can be out of view.
  errorLine.scrollIntoView({ block: 'nearest' });
  status.textContent = text;
}

// The text beside the button does not follow it: it goes once the button moves. A scroll event can also come late,
// from before the text was placed. The check mark stays.
stream.addEventListener('scroll', () => {
  if (doneButton && Math.abs(doneButton.getBoundingClientRect().top - doneTop) > 1) {
    status.classList.remove('shown');
  }
});

/**
 * @param {string} name
 * @param {string} path
 */
function createIcon(name, path) {
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
  svg.setAttribute('class', name);
  svg.setAttribute('viewBox', '0 0 16 16');
  svg.setAttribute('aria-hidden', 'true');
  const line = document.createElementNS('http://www.w3.org/2000/svg', 'path');
  line.setAttribute('d', path);
  svg.append(line);
  return svg;
}
