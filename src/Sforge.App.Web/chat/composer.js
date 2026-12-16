// @ts-check
// The message box under the conversation: drafts, sending, and the question before a second agent starts.
import { send, t } from '../shared/bridge.js';
import { byId, setText, showText } from './dom.js';

/** @typedef {import('../shared/bridge.js').HeaderView} HeaderView */

const form = byId('composer');
const box = /** @type {HTMLTextAreaElement} */ (byId('box'));
const sendButton = byId('send');
const confirm = byId('confirm');
const confirmYes = byId('confirm-yes');
const confirmNo = byId('confirm-no');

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
// what it holds, so leaving it empty removes the draft.
box.addEventListener('input', () => {
  isEdited = true;
  confirm.hidden = true;
  if (shown?.page?.isNew) {
    send({ type: 'draft', text: box.value });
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
