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

/** @type {string | null} */
let workspaceId = null;

// False while the box holds only what the app put there (the prefill, or nothing).
let isEdited = false;

/** @type {Map<string, string>} Unsent texts of the workspaces that are not shown. */
const drafts = new Map();

/** @type {{ workspaceId: string, text: string } | null} What was sent last; the app's answers do not name it. */
let lastSent = null;

// Whether the answer to lastSent is still to come.
let isSending = false;

export function initComposer() {
  box.ariaLabel = t('chat.composer.label');
  setText(byId('hint'), t('chat.composer.hint'));
  setText(confirmYes, t('chat.confirm.yes'));
  setText(byId('confirm-no'), t('chat.confirm.no'));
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
  showSending(isSending);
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
  isSending = false;
}

export function focusComposer() {
  box.focus();
}

// aria-disabled instead of disabled: the button keeps the focus while a send is under way.
/** @param {boolean} value */
function showSending(value) {
  isSending = value;
  sendButton.ariaDisabled = String(isSending || box.disabled);
}

/** @param {boolean} isConfirmed */
function sendText(isConfirmed) {
  if (!workspaceId || box.disabled || isSending) {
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
  lastSent = { workspaceId, text };
  showSending(true);
  send({ type: 'send', workspaceId, text, confirmed: isConfirmed });
}

/** @param {boolean} isSent */
export function onSendResult(isSent) {
  showSending(false);
  if (!isSent || !lastSent) {
    return;
  }
  const sent = lastSent;
  lastSent = null;
  if (sent.workspaceId !== workspaceId) {
    if (drafts.get(sent.workspaceId)?.trim() === sent.text) {
      drafts.delete(sent.workspaceId);
    }
    return;
  }
  // What was typed behind it meanwhile stays.
  const text = box.value.trimStart();
  if (text.startsWith(sent.text)) {
    box.value = text.slice(sent.text.length).trimStart();
    isEdited = box.value !== '';
  }
  if (document.activeElement === sendButton) {
    box.focus();
  }
}

/** @param {string} question */
export function onConfirmStart(question) {
  showSending(false);
  if (lastSent?.workspaceId === workspaceId) {
    setText(byId('question'), question);
    confirm.hidden = false;
    confirmYes.focus();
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

byId('confirm-no').addEventListener('click', cancelConfirm);

confirm.addEventListener('keydown', (event) => {
  if (event.key === 'Escape') {
    event.preventDefault();
    cancelConfirm();
  }
});
