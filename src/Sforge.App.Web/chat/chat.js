// @ts-check
// The agent conversation of a workspace. The app sends what to show; the page keeps only what is expanded, the
// typed texts, and the scroll position.
import { connect, send, t } from '../shared/bridge.js';
import { focusComposer, initComposer, onConfirmStart, onSendResult, showComposer } from './composer.js';
import { byId, setText, showText } from './dom.js';
import { createEntry, keyOf, refreshTimes } from './entries.js';
import { isWebLink } from './markdown.js';

/** @typedef {import('../shared/bridge.js').HeaderView} HeaderView */
/** @typedef {import('../shared/bridge.js').EntryView} EntryView */

const stream = byId('stream');
const notice = byId('notice');
const typing = byId('typing');
const stop = byId('stop');

/** @type {Map<number, ReturnType<typeof createEntry>>} */
const entries = new Map();

/** @type {HeaderView | null} */
let header = null;

// ---------- scroll ----------

// Whether the end was in view before a change; then it stays in view.
let isPinned = true;

function readPinned() {
  isPinned = stream.scrollHeight - stream.scrollTop - stream.clientHeight < 40;
}

function followEnd() {
  if (isPinned) {
    stream.scrollTop = stream.scrollHeight;
  }
}

// Messages read the position themselves; these two keep it current for a change of the panel's or the box's size.
stream.addEventListener('scroll', readPinned);
stream.addEventListener('click', readPinned);
new ResizeObserver(followEnd).observe(stream);

// ---------- content ----------

/** @param {HeaderView} next */
function showHeader(next) {
  header = next;
  byId('head').hidden = !next.workspaceId;
  const title = byId('title');
  setText(title, next.title ?? '');
  title.title = next.title ?? '';
  byId('dot').className = `sdot ${next.stateKey}`;
  byId('state').dataset.state = next.stateKey;
  setText(byId('state'), next.stateText);
  typing.hidden = next.stateKey !== 'working';
  showComposer(next);
  if (!next.canStop && document.activeElement === stop) {
    focusComposer();
  }
  stop.hidden = !next.canStop;
  showNotice();
}

// In place of the conversation while it is empty, above the composer otherwise.
function showNotice() {
  const isEmpty = entries.size === 0;
  if (isEmpty) {
    stream.prepend(notice);
  } else {
    stream.after(notice);
  }
  notice.className = isEmpty ? 'empty' : 'notice';
  showText(notice, header?.notice);
}

/** @param {EntryView} view */
function showEntry(view) {
  const shown = entries.get(view.id);
  if (shown?.key === keyOf(view)) {
    shown.update(view);
    return;
  }
  const entry = createEntry(view);
  entries.set(view.id, entry);
  if (!shown) {
    typing.before(entry.element);
    return;
  }
  const hadFocus = shown.element.contains(document.activeElement);
  shown.element.replaceWith(entry.element);
  if (hadFocus) {
    focusComposer();
  }
}

/**
 * The same workspace again keeps its open outputs, a typed denial reason, and the scroll position.
 * @param {HeaderView} nextHeader
 * @param {EntryView[]} views
 */
function showConversation(nextHeader, views) {
  const isSame = header?.workspaceId === nextHeader.workspaceId;
  const kept = new Set(isSame ? views.map((view) => view.id) : []);
  for (const [id, { element }] of entries) {
    if (!kept.has(id)) {
      element.remove();
      entries.delete(id);
    }
  }
  isPinned ||= !isSame;
  views.forEach(showEntry);
  showHeader(nextHeader);
}

/** @param {'none' | 'permission' | 'end'} target */
function focusOn(target) {
  isPinned ||= target === 'end';
  const card = target === 'permission' && stream.querySelector('[data-kind="permission"]');
  if (card) {
    card.scrollIntoView({ block: 'center' });
    // While the reason box is open the default button is hidden, and the box is where the developer was.
    const button = /** @type {HTMLElement} */ (card.querySelector('[data-default]'));
    const reason = /** @type {HTMLElement} */ (card.querySelector('input'));
    (button.checkVisibility() ? button : reason).focus();
    readPinned();
  }
}

// ---------- events ----------

stop.addEventListener('click', () => {
  if (header?.workspaceId) {
    send({ type: 'stop', workspaceId: header.workspaceId });
  }
});

// A link never navigates the page; the app opens it in the browser.
for (const type of ['click', 'auxclick']) {
  stream.addEventListener(type, (event) => {
    const url = /** @type {Element} */ (event.target).closest('a')?.getAttribute('href');
    if (url) {
      event.preventDefault();
      if (type === 'click' && isWebLink(url)) {
        send({ type: 'open-link', url });
      }
    }
  });
}

setInterval(() => refreshTimes(stream), 30_000);

connect(
  () => {
    setText(byId('role'), t('chat.role.lead'));
    setText(stop, t('chat.stop'));
    setText(typing, t('chat.typing'));
    initComposer();
  },
  (message) => {
    readPinned();
    switch (message.type) {
      case 'conversation':
        showConversation(message.header, message.entries);
        break;
      case 'header':
        showHeader(message.header);
        break;
      case 'entry':
        showEntry(message.entry);
        showNotice();
        break;
      case 'focus':
        focusOn(message.target);
        break;
      case 'send-result':
        onSendResult(message.workspaceId, message.sent);
        break;
      case 'confirm-start':
        onConfirmStart(message.workspaceId, message.question);
        break;
    }
    followEnd();
  },
);
