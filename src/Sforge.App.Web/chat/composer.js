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

/** @type {string | null} */
let workspaceId = null;

// False while the box holds only what the app put there (the prefill, or nothing).
let isEdited = false;

/** @type {Map<string, string>} Unsent texts of the workspaces that are not shown. */
const drafts = new Map();

/** @type {Map<string, string>} The text of each workspace whose send the app has not answered yet. */
const pending = new Map();

export function initComposer() {
  box.ariaLabel = t('chat.composer.label');
  setText(byId('hint'), t('chat.composer.hint'));
  setText(confirmYes, t('chat.confirm.yes'));
  setText(confirmNo, t('chat.confirm.no'));
}

/** @param {HeaderView} header */
export function showComposer(header) {
  const next = header.workspaceId ?? null;
  if (next !== workspaceId) {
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
  showText(byId('warning'), composer.warning);
  showSending();
}

/** @param {string | null} next */
function switchTo(next) {
  if (workspaceId && isEdited && box.value) {
    drafts.set(workspaceId, box.value);
  }
  workspaceId = next;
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
  sendButton.ariaDisabled = String(box.disabled || pending.has(workspaceId ?? ''));
}

/** @param {boolean} isConfirmed */
function sendText(isConfirmed) {
  if (!workspaceId || box.disabled || pending.has(workspaceId)) {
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
  pending.set(workspaceId, text);
  showSending();
  send({ type: 'send', workspaceId, text, confirmed: isConfirmed });
}

/**
 * @param {string} id
 * @param {boolean} isSent
 */
export function onSendResult(id, isSent) {
  const sent = pending.get(id);
  pending.delete(id);
  showSending();
  if (!isSent || sent === undefined) {
    return;
  }
  if (id !== workspaceId) {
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
 * @param {string} id
 * @param {string} question
 */
export function onConfirmStart(id, question) {
  pending.delete(id);
  showSending();
  if (id === workspaceId) {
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

// The question was about the text as it was; a changed text is asked about again.
box.addEventListener('input', () => {
  isEdited = true;
  confirm.hidden = true;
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
