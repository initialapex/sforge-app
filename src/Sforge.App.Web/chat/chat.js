// @ts-check
// The agent conversation of a workspace (the chat panel) or of a chat (the 對話 page). The app sends what to show;
// the page keeps only what is expanded, the typed texts, and the scroll position.
import { connect, send, t } from '../shared/bridge.js';
import { focusComposer, initComposer, keyOfHeader, onConfirmStart, onSendResult, showComposer } from './composer.js';
import { clearCopyResult, onCopyResult } from './copy.js';
import { byId, create, createButton, setText, showText } from './dom.js';
import { createEntry, keyOf, refreshTimes } from './entries.js';
import { isWebLink } from './markdown.js';
import { createPlace } from './place.js';

/** @typedef {import('../shared/bridge.js').HeaderView} HeaderView */
/** @typedef {import('../shared/bridge.js').EntryView} EntryView */
/** @typedef {import('../shared/bridge.js').OpenedWorkspaceView} OpenedWorkspaceView */

const stream = byId('stream');
const notice = byId('notice');
const typing = byId('typing');
const stop = byId('stop');
const form = byId('composer');
const newChat = byId('new');
const wsChip = /** @type {HTMLButtonElement} */ (byId('ws-chip'));
const readOnly = byId('readonly');

/** @type {Map<number, ReturnType<typeof createEntry>>} */
const entries = new Map();

/** @type {HeaderView | null} */
let header = null;

// ---------- scroll ----------

// Whether the end was in view before a change; then it stays in view.
let isPinned = true;

// While a waiting card is in use the page keeps the card's place instead (guards).
const place = createPlace(stream, () => followEnd());

const toEnd = () => stream.scrollHeight - stream.scrollTop - stream.clientHeight;

let topBefore = 0;
function readPinned() {
  const isAtEnd = toEnd() < 40;
  // Only a scroll up is a wish to leave the end. What comes below is none, such as the countdown of an answer that was picked
  // on another screen. The page scrolls by itself while a card keeps its place: there the card has to go down.
  const wentDown = place.read() > 0;
  const isUp = place.isHeld() ? wentDown : stream.scrollTop < topBefore;
  topBefore = stream.scrollTop;
  if (isAtEnd || isUp) {
    isPinned = isAtEnd;
  }
}

// An entry is about to change its height and keeps its own place (keep-place): the list does not follow that change.
let isPlaceKept = false;

/** @param {boolean} [isNews] False for a change that the end does not follow. */
function followEnd(isNews = true) {
  const wasKept = isPlaceKept;
  isPlaceKept = false;
  if (place.take()) {
    place.keep();
  } else if (!wasKept && isNews && isPinned) {
    stream.scrollTop = stream.scrollHeight;
  }
}

// The developer asked for the end, wherever the pointer is.
function goToEnd() {
  place.free();
  isPinned = true;
  stream.scrollTop = stream.scrollHeight;
}

// Messages read the position themselves; these keep it current for a change of the panel's or the box's size.
stream.addEventListener('scroll', readPinned);
let toEndBefore = 0;
stream.addEventListener('click', () => { toEndBefore = toEnd(); }, true);
stream.addEventListener('click', () => {
  readPinned();
  if (toEnd() > toEndBefore) {
    // The click opened something: that stays in view.
    isPinned = toEnd() < 40;
  }
});
stream.addEventListener('keep-place', () => {
  isPlaceKept = true;
  // The entry scrolls the list itself now: where its card is then, is its place.
  queueMicrotask(() => place.read());
});
const sizes = new ResizeObserver(() => followEnd());
sizes.observe(stream);
// An entry can change its height without a message, such as a long message that collapses once it is laid out.
const entrySizes = new ResizeObserver(() => place.keep());

// ---------- the 對話 page's parts ----------

// The green 已開工作區 card of a chat that opened a workspace; it says 已結束 and has no button once that has ended.
const wsState = create('div', { class: 'k' });
const wsGo = createButton('', 'chat-workspace-go', () => openWorkspace(), 'btn small pri');
const wsTitle = create('div');
const wsDetail = create('div', { class: 'id' });
const wsCard = create('div', { class: 'ev-ws', dataId: 'chat-workspace-opened' },
  create('div', { class: 'txt' }, wsState, wsTitle, wsDetail),
  wsGo);

// 不用處理 and 再試一次 under the last failure card.
const dismissButton = createButton('', 'chat-dismiss', () => {
  if (header?.conversation) {
    send({ type: 'dismiss-failure', conversation: header.conversation });
  }
});
const retryButton = createButton('', 'chat-retry', () => {
  if (header?.conversation) {
    send({ type: 'retry', conversation: header.conversation });
  }
}, 'btn small pri');
const failureActions = create('div', { class: 'a' }, dismissButton, retryButton);

function openWorkspace() {
  const workspace = header?.page?.workspace;
  if (workspace) {
    send({ type: 'open-workspace', workspaceId: workspace.id });
  }
}

/** @param {OpenedWorkspaceView | null | undefined} workspace */
function showWorkspace(workspace) {
  wsChip.hidden = !workspace;
  if (!workspace) {
    wsCard.remove();
    return;
  }
  const ended = workspace.endedText;
  setText(wsChip, ended ? `⧉ ${workspace.id} · ${ended}` : `⧉ ${workspace.id} ›`);
  wsChip.title = ended ? wsChip.textContent ?? '' : t('chat.workspace.go');
  wsChip.disabled = !!ended;
  wsChip.classList.toggle('new', workspace.isNew && !ended);
  setText(wsState, ended ?? t('chat.workspace.opened'));
  wsGo.hidden = !!ended;
  wsCard.classList.toggle('ended', !!ended);
  // The list has no title for an ended workspace any more: its id stands in, and is not repeated below.
  wsDetail.hidden = workspace.detail === workspace.title;
  setText(wsTitle, workspace.title);
  setText(wsDetail, workspace.detail);
  const anchor = workspace.afterEntry == null ? undefined : entries.get(workspace.afterEntry)?.element;
  if (anchor) {
    if (anchor.nextElementSibling !== wsCard) {
      anchor.after(wsCard);
    }
  } else if (!wsCard.isConnected) {
    typing.before(wsCard);
  }
}

// The failure card that the actions belong to is the last one; the card carries chat-failed while it offers them.
function placeFailureActions() {
  const failures = [...stream.querySelectorAll('[data-kind="failure"]')].map((element) => /** @type {HTMLElement} */ (element));
  for (const failure of failures) {
    failure.dataset.id = `entry-${failure.dataset.entry}`;
  }
  const last = failures.at(-1);
  if (header?.page?.canRetry && last) {
    last.dataset.id = 'chat-failed';
    if (failureActions.parentElement !== last) {
      last.append(failureActions);
    }
  } else {
    failureActions.remove();
  }
}

// The new-chat prompt takes the place of the conversation, with the composer in it.
/** @param {boolean} isNew */
function showNew(isNew) {
  newChat.hidden = !isNew;
  stream.hidden = isNew;
  if (isNew && form.parentElement !== byId('new-slot')) {
    byId('new-slot').append(form);
  } else if (!isNew && form.previousElementSibling !== newChat) {
    newChat.after(form);
  }
  document.body.classList.toggle('new', isNew);
}

// ---------- content ----------

/** @param {HeaderView} next */
function showHeader(next) {
  header = next;
  const isNew = next.page?.isNew === true;
  byId('head').hidden = !keyOfHeader(next) || isNew;
  const title = byId('title');
  setText(title, next.title ?? '');
  title.title = next.title ?? '';
  title.hidden = next.page?.hidesTitle === true;
  document.body.classList.toggle('beside', title.hidden);
  byId('dot').className = `sdot ${next.stateKey}`;
  byId('state').dataset.state = next.stateKey;
  setText(byId('state'), next.stateText);
  byId('role').hidden = next.page?.isChat === true;
  typing.hidden = next.stateKey !== 'working' || isNew;
  // Who works: null is the lead agent, a text names a background subagent (typing-subagent).
  setText(typing, next.typingText ?? t('chat.typing'));
  showNew(isNew);
  showComposer(next);
  readOnly.hidden = next.page?.isReadOnly !== true;
  if (!next.canStop && document.activeElement === stop) {
    focusComposer();
  }
  stop.hidden = !next.canStop;
  showWorkspace(next.page?.workspace);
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

/**
 * @param {EntryView} view
 * @returns {boolean} True when it was updated in place.
 */
function showEntry(view) {
  const shown = entries.get(view.id);
  if (shown?.key === keyOf(view)) {
    shown.update(view);
    return true;
  }
  const entry = createEntry(view);
  entries.set(view.id, entry);
  entrySizes.observe(entry.element, { box: 'border-box' });
  if (view.permission) {
    // A card gets its last row, 顯示全部, only once it is laid out; its buttons must stay in view.
    sizes.observe(entry.element);
  }
  if (!shown) {
    typing.before(entry.element);
    return false;
  }
  const hadFocus = shown.element.contains(document.activeElement);
  shown.dispose?.();
  entrySizes.unobserve(shown.element);
  if (view.ask) {
    // The app says what became of a question, on whichever screen it was answered; the log would say it a second time.
    entry.element.ariaLive = 'off';
  }
  shown.element.replaceWith(entry.element);
  if (hadFocus) {
    const target = /** @type {HTMLElement | null} */ (entry.element.querySelector('[data-focus]'));
    if (target) {
      target.focus();
    } else {
      focusComposer();
    }
  }
  return false;
}

/**
 * An entry that changed. A card that came by itself, and every card when one of them left or changed its height, takes no
 * press for a moment (arrival.js). A question that stays changes with what the developer picks, here or on another screen:
 * that is no arrival.
 * @param {EntryView} view
 * @returns {boolean} True when it was updated in place.
 */
function showNews(view) {
  const shown = entries.get(view.id);
  const height = shown?.element.offsetHeight;
  const isUpdate = showEntry(view);
  const now = entries.get(view.id);
  if (!shown) {
    now?.arrive?.();
  } else if ((shown.arrive ?? now?.arrive) && !(isUpdate && view.kind === 'ask') && (now !== shown || now.element.offsetHeight !== height)) {
    entries.forEach((entry) => entry.arrive?.());
  }
  return isUpdate;
}

/**
 * The same conversation again keeps its open outputs, a typed denial reason, and the scroll position.
 * @param {HeaderView} nextHeader
 * @param {EntryView[]} views
 */
function showConversation(nextHeader, views) {
  const isSame = keyOfHeader(header) === keyOfHeader(nextHeader);
  const kept = new Set(isSame ? views.map((view) => view.id) : []);
  for (const [id, { element, dispose }] of entries) {
    if (!kept.has(id)) {
      dispose?.();
      entrySizes.unobserve(element);
      element.remove();
      entries.delete(id);
    }
  }
  if (!isSame) {
    wsCard.remove();
    clearCopyResult();
    place.free();
  }
  isPinned ||= !isSame;
  views.forEach((view) => showEntry(view));
  showHeader(nextHeader);
}

/** @param {'none' | 'permission' | 'end' | 'composer'} target */
function focusOn(target) {
  if (target === 'end') {
    goToEnd();
  }
  if (target === 'composer') {
    focusComposer();
    return;
  }
  // A waiting permission card or question card, whichever comes first; one whose answer was refused waits for nothing.
  const card = target === 'permission'
    && (stream.querySelector('[data-kind="permission"]:not(.gone), [data-kind="ask"]') ?? stream.querySelector('.gone'));
  if (card) {
    place.free();
    card.scrollIntoView({ block: 'center' });
    if (card.matches('[data-kind="ask"]')) {
      // The question card: its first option tile, or the line that goes to it.
      /** @type {HTMLElement | null} */ (card.querySelector('.opt, [data-focus]'))?.focus();
    } else {
      entries.get(Number(/** @type {HTMLElement} */ (card).dataset.entry))?.focus?.();
    }
    readPinned();
  }
}

// ---------- events ----------

stop.addEventListener('click', () => {
  if (keyOfHeader(header)) {
    send({ type: 'stop', workspaceId: header?.workspaceId ?? null, conversation: header?.conversation ?? null });
  }
});

wsChip.addEventListener('click', openWorkspace);

byId('readonly-new').addEventListener('click', () => send({ type: 'new-chat' }));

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
    setText(byId('new-title'), t('chat.new.title'));
    setText(byId('new-intro'), t('chat.new.intro'));
    setText(wsGo, t('chat.workspace.go'));
    setText(retryButton, t('chat.retry'));
    setText(dismissButton, t('inbox.failed.dismiss'));
    setText(byId('readonly-text'), t('chat.readOnly.note'));
    setText(byId('readonly-new'), t('chat.readOnly.new'));
    initComposer();
  },
  (message) => {
    readPinned();
    if (message.type === 'copy-result') {
      // Not a change of the conversation: the button must stay under the pointer.
      onCopyResult(message.id, message.copied);
      return;
    }
    let isAskUpdate = false;
    switch (message.type) {
      case 'conversation':
        showConversation(message.header, message.entries);
        break;
      case 'header':
        showHeader(message.header);
        break;
      case 'entry': {
        const isNew = !entries.has(message.entry.id);
        isAskUpdate = showNews(message.entry) && message.entry.kind === 'ask';
        showNotice();
        if (isNew && isPinned && message.entry.kind === 'me') {
          goToEnd();
        }
        break;
      }
      case 'focus':
        focusOn(message.target);
        break;
      case 'send-result':
        onSendResult(message.conversation ?? message.workspaceId ?? '', message.sent);
        break;
      case 'confirm-start':
        onConfirmStart(message.conversation ?? message.workspaceId ?? '', message.question);
        break;
    }
    placeFailureActions();
    // A question card changes under the pointer that picks: its options stay where they are (its countdown is sticky).
    followEnd(!isAskUpdate);
  },
);
