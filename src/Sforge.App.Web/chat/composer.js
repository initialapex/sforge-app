// @ts-check
// The message box under the conversation: drafts, sending, and the question before a second agent starts.
import { send, t } from '../shared/bridge.js';
import { byId, create, setText, showText } from './dom.js';

/** @typedef {import('../shared/bridge.js').HeaderView} HeaderView */
/** @typedef {import('../shared/bridge.js').PermissionModeView} PermissionModeView */
/** @typedef {import('../shared/bridge.js').PermissionMode} PermissionMode */

const form = byId('composer');
const box = /** @type {HTMLTextAreaElement} */ (byId('box'));
const sendButton = byId('send');
const confirm = byId('confirm');
const confirmYes = byId('confirm-yes');
const confirmNo = byId('confirm-no');
const modeButton = byId('mode');
const modeMenu = byId('mode-menu');
const modeError = byId('mode-error');
const modeRetry = byId('mode-retry');

/**
 * The key of the shown conversation: the header's conversation, else its workspace (the chat panel).
 * @param {HeaderView | null} header
 * @returns {string | null}
 */
export function keyOfHeader(header) {
  return header?.conversation ?? header?.workspaceId ?? null;
}

/** @type {string | null} */
let key = null;

/** @type {HeaderView | null} The head whose conversation the box writes to. */
let shown = null;

// False while the box holds only what the app put there (the prefill, or nothing).
let isEdited = false;

/** @type {Map<string, string>} Unsent texts of the conversations that are not shown. */
const drafts = new Map();

/** @type {Map<string, string>} The text of each conversation whose send the app has not answered yet. */
const pending = new Map();

export function initComposer() {
  box.ariaLabel = t('chat.composer.label');
  setText(byId('hint'), t('chat.composer.hint'));
  setText(confirmYes, t('chat.confirm.yes'));
  setText(confirmNo, t('chat.confirm.no'));
}

/** @param {HeaderView} header */
export function showComposer(header) {
  const next = keyOfHeader(header);
  shown = header;
  if (next !== key) {
    switchTo(next);
  }

  const composer = header.composer;
  form.hidden = !composer;
  if (!composer) {
    return;
  }
  const prefill = composer.prefill ?? '';
  if (!isEdited && box.value !== prefill) {
    box.value = prefill;
  }
  box.placeholder = composer.placeholder;
  box.disabled = !composer.isEnabled;
  confirm.hidden ||= box.disabled;
  setText(sendButton, composer.buttonText);
  setText(byId('hint'), composer.hint ?? t('chat.composer.hint'));
  showText(byId('warning'), composer.warning);
  showSending();
  showMode(composer.mode ?? null);
}

/** @param {string | null} next */
function switchTo(next) {
  if (key && isEdited && box.value) {
    drafts.set(key, box.value);
  }
  key = next;
  const draft = drafts.get(next ?? '');
  drafts.delete(next ?? '');
  isEdited = draft !== undefined;
  box.value = draft ?? '';
  confirm.hidden = true;
  closeModeMenu(false);
}

export function focusComposer() {
  box.focus();
}

// aria-disabled instead of disabled: the button keeps the focus while a send is under way.
function showSending() {
  sendButton.ariaDisabled = String(box.disabled || pending.has(key ?? ''));
}

/** @param {boolean} isConfirmed */
function sendText(isConfirmed) {
  if (!key || box.disabled || pending.has(key)) {
    return;
  }
  confirm.hidden = true;
  const text = box.value.trim();
  if (!text) {
    box.focus();
    return;
  }
  // From here the text is the developer's: a new prefill must not replace it when the send fails.
  isEdited = true;
  pending.set(key, text);
  showSending();
  send({
    type: 'send',
    workspaceId: shown?.workspaceId ?? null,
    text,
    confirmed: isConfirmed,
    conversation: shown?.conversation ?? null,
  });
}

/**
 * @param {string} id The key the send named.
 * @param {boolean} isSent
 */
export function onSendResult(id, isSent) {
  const sent = pending.get(id);
  pending.delete(id);
  showSending();
  if (!isSent || sent === undefined) {
    return;
  }
  if (id !== key) {
    if (drafts.get(id)?.trim() === sent) {
      drafts.delete(id);
    }
    return;
  }
  // What was typed behind it meanwhile stays.
  const text = box.value.trimStart();
  if (text.startsWith(sent)) {
    box.value = text.slice(sent.length).trimStart();
    isEdited = box.value !== '';
  }
  if (document.activeElement === sendButton) {
    box.focus();
  }
}

/**
 * @param {string} id The key the send named.
 * @param {string} question
 */
export function onConfirmStart(id, question) {
  pending.delete(id);
  showSending();
  if (id === key) {
    setText(byId('question'), question);
    confirm.hidden = false;
    confirmNo.focus();
  }
}

function cancelConfirm() {
  confirm.hidden = true;
  box.focus();
}

form.addEventListener('submit', (event) => {
  event.preventDefault();
  sendText(false);
});

box.addEventListener('keydown', (event) => {
  if (event.key === 'Enter' && event.ctrlKey && !event.isComposing) {
    event.preventDefault();
    if (!event.repeat) {
      sendText(false);
    }
  }
});

// The question was about the text as it was; a changed text is asked about again. The new-chat prompt tells the app
// what it holds and which draft it is (there may be several), so leaving it empty removes that draft.
box.addEventListener('input', () => {
  isEdited = true;
  confirm.hidden = true;
  if (shown?.page?.isNew) {
    send({ type: 'draft', text: box.value, conversation: key });
  }
});

confirmYes.addEventListener('click', () => {
  sendText(true);
  box.focus();
});

confirmNo.addEventListener('click', cancelConfirm);

confirm.addEventListener('keydown', (event) => {
  if (event.key === 'Escape') {
    event.preventDefault();
    cancelConfirm();
  }
});

// The permission mode button at the composer's bottom left and its menu, which opens upward (gui-design). A pick goes
// to the app, which saves it as the default and switches a running claude; the head that follows shows the result.

/** @type {PermissionModeView | null} */
let mode = null;

/** @param {PermissionModeView | null} next */
function showMode(next) {
  mode = next;
  modeButton.hidden = !next;
  modeError.hidden = !next?.error;
  if (!next) {
    closeModeMenu(false);
    return;
  }
  modeButton.classList.toggle('busy', next.isSwitching);
  // aria-disabled instead of disabled: the button keeps the focus while claude answers.
  modeButton.ariaDisabled = String(next.isSwitching);
  setText(byId('mode-label'), next.isSwitching ? '' : next.label);
  setText(byId('mode-text'), next.text);
  setText(byId('mode-error-text'), next.error ?? '');
  setText(modeRetry, next.retryText ?? '');
  if (next.isSwitching) {
    closeModeMenu(false);
  } else if (!modeMenu.hidden) {
    markCurrentMode();
  }
}

/** @returns {HTMLElement[]} */
function modeItems() {
  return [...modeMenu.querySelectorAll('[role="menuitemradio"]')].map((item) => /** @type {HTMLElement} */ (item));
}

function openModeMenu() {
  if (!mode || mode.isSwitching) {
    return;
  }
  const title = create('li', { class: 'head', text: mode.menuTitle });
  title.role = 'presentation';
  const items = mode.choices.map((choice, at) => {
    const check = create('span', { class: 'chk' });
    check.ariaHidden = 'true';
    const key = create('span', { class: 'key', text: String(at + 1) });
    key.ariaHidden = 'true';
    const item = create('li', { dataId: `chat-mode-${choice.mode}` },
      check, create('span', { class: 'n', text: choice.text }), key, create('span', { class: 'd', text: choice.detail }));
    item.role = 'menuitemradio';
    item.tabIndex = -1;
    item.dataset.mode = choice.mode;
    item.addEventListener('click', () => pickMode(choice.mode));
    return item;
  });
  modeMenu.ariaLabel = mode.menuTitle;
  modeMenu.replaceChildren(title, ...items);
  markCurrentMode();
  modeMenu.hidden = false;
  modeButton.ariaExpanded = 'true';
  (items.find((item) => item.ariaChecked === 'true') ?? items[0])?.focus();
}

function markCurrentMode() {
  for (const item of modeItems()) {
    const isCurrent = item.dataset.mode === mode?.mode;
    item.ariaChecked = String(isCurrent);
    setText(/** @type {HTMLElement} */ (item.querySelector('.chk')), isCurrent ? '✓' : '');
  }
}

/** @param {boolean} returnFocus True when the focus goes back to the button (Esc). */
function closeModeMenu(returnFocus) {
  if (modeMenu.hidden) {
    return;
  }
  modeMenu.hidden = true;
  modeButton.ariaExpanded = 'false';
  if (returnFocus) {
    modeButton.focus();
  }
}

/** @param {PermissionMode} picked */
function pickMode(picked) {
  closeModeMenu(false);
  // The developer goes on typing.
  box.focus();
  send({
    type: 'permission-mode',
    workspaceId: shown?.workspaceId ?? null,
    mode: picked,
    conversation: shown?.conversation ?? null,
  });
}

/** @param {number} step */
function moveInModeMenu(step) {
  const items = modeItems();
  const at = items.indexOf(/** @type {HTMLElement} */ (document.activeElement));
  items[(at + step + items.length) % items.length]?.focus();
}

modeButton.addEventListener('click', () => {
  if (modeMenu.hidden) {
    openModeMenu();
  } else {
    closeModeMenu(true);
  }
});

modeButton.addEventListener('keydown', (event) => {
  if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
    event.preventDefault();
    openModeMenu();
  }
});

modeMenu.addEventListener('keydown', (event) => {
  const focused = /** @type {HTMLElement} */ (document.activeElement);
  if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
    event.preventDefault();
    moveInModeMenu(event.key === 'ArrowDown' ? 1 : -1);
  } else if (event.key === 'Home' || event.key === 'End') {
    event.preventDefault();
    const items = modeItems();
    (event.key === 'Home' ? items[0] : items[items.length - 1])?.focus();
  } else if ((event.key === 'Enter' || event.key === ' ') && focused.dataset.mode) {
    event.preventDefault();
    pickMode(/** @type {PermissionMode} */ (focused.dataset.mode));
  } else if (/^[1-9]$/.test(event.key)) {
    const choice = mode?.choices[Number(event.key) - 1];
    if (choice) {
      event.preventDefault();
      pickMode(choice.mode);
    }
  } else if (event.key === 'Escape') {
    event.preventDefault();
    closeModeMenu(true);
  } else if (event.key === 'Tab') {
    closeModeMenu(false);
  }
});

// A click anywhere else closes the menu.
document.addEventListener('pointerdown', (event) => {
  const target = /** @type {Node} */ (event.target);
  if (!modeMenu.hidden && !modeMenu.contains(target) && !modeButton.contains(target)) {
    closeModeMenu(false);
  }
});

modeRetry.addEventListener('click', () => {
  send({ type: 'permission-mode-retry', workspaceId: shown?.workspaceId ?? null, conversation: shown?.conversation ?? null });
});
