// @ts-check
// The waiting question card of an AskUserQuestion prompt. It shows the same content and the same picks as the card on
// the workshop: every pick goes to the app, and the draft that comes back is what the card shows (drafts-in-hub).
import { send, t } from '../shared/bridge.js';
import { createEarlyHint, guardArrival } from './arrival.js';
import { create, createButton, setText, showText } from './dom.js';
import { plainText, render, renderInline } from './markdown.js';

/** @typedef {import('../shared/bridge.js').EntryView} EntryView */
/** @typedef {import('../shared/bridge.js').AskView} AskView */
/** @typedef {import('../shared/bridge.js').AskQuestionView} AskQuestionView */
/** @typedef {import('../shared/bridge.js').AskOptionContentView} AskOptionContentView */
/** @typedef {import('../shared/bridge.js').AskDraftView} AskDraftView */
/** @typedef {{ options: number[], other: string | null }} Pick `other` is null when 其他 is not picked. */

const COUNTDOWN_MS = 5000;

// How long the card waits for what the app makes of a pick or a send before it shows the app's last word again.
const REPLY_MS = 3000;

/** @type {Pick} */
const NO_PICK = { options: [], other: null };

/**
 * The card: per question the cause, the question, the options and the advice, then one row that holds 送出回答 or, on a
 * single question, the countdown. It is updated in place while it waits.
 * @param {EntryView} first
 */
export function ask(first) {
  const { requestId, questions } = /** @type {AskView} */ (first.ask);
  // A pick on a single question that takes one option is sent by itself (panel-one-click).
  const isOneClick = questions.length === 1 && !questions[0].multiSelect;
  // Option 1 of a local Merge card is the exception: 送出回答 is its second step (undo-scope).
  const isMerge = questions.length === 1 && questions[0].header === 'Merge';

  /** @type {import('../shared/bridge.js').AskCountdownView | null} */
  let countdown = null;
  /** @type {number | undefined} The option that counts down. */
  let counted;
  /** @type {string | null} */
  let error = null;
  let isSending = false;
  let isShown = false;
  let sendTimer = 0;
  let tickTimer = 0;

  const title = create('b', { dataId: `ask-title-${requestId}` });
  const cards = questions.map((question, index) => createQuestion(requestId, question, index, () => {
    early.clear();
    refresh();
  }));
  const index = create('div', { class: 'index' }, ...cards.map((card) => card.indexRow));
  index.role = 'group';
  index.hidden = cards.length < 2;

  const early = createEarlyHint(`ask-early-${requestId}`);
  const errorLine = create('p', { class: 'senderr', dataId: `ask-send-error-${requestId}` });
  const hint = create('span', { class: 'missing', text: t('ask.sendHint'), dataId: `ask-send-hint-${requestId}` });
  const missing = create('span', { class: 'missing', dataId: `ask-missing-${requestId}` });
  missing.role = 'status';
  const sendButton = createButton(t('ask.send'), `ask-send-${requestId}`, trySend, 'btn small pri');
  const row = create('div', { class: 'a' }, hint, missing, sendButton);

  const countText = create('b');
  const countSeconds = create('span', { class: 'sec', dataId: `ask-countdown-text-${requestId}` });
  const meter = create('span', { class: 'meter' });
  meter.ariaHidden = 'true';
  const undoButton = createButton(t('ask.undo'), `ask-undo-${requestId}`, undo);
  const nowButton = createButton(t('ask.sendNow'), `ask-send-now-${requestId}`, trySend, 'btn small pri');
  undoButton.dataset.exempt = '';
  addKey(undoButton, 'Esc', 'Escape');
  addKey(nowButton, 'Ctrl+Enter', 'Control+Enter');
  const bar = create('div', { class: 'count', dataId: `ask-countdown-${requestId}` },
    create('span', { class: 'what' }, countText, countSeconds), undoButton, nowButton, meter);
  // The seconds are not read out; the app says the start and the end.
  bar.ariaLive = 'off';
  // A long answer makes the bar high: what gets the focus scrolls clear of all of it (chat.css).
  const barSize = new ResizeObserver(() => element.style.setProperty('--bar-height', `${bar.offsetHeight}px`));
  barSize.observe(bar);

  const foot = create('div', { class: 'foot' }, errorLine, row, bar);
  const element = create('div', { class: 'ev-ask' }, title, index, ...cards.map((card) => card.element), foot, early.element);
  element.role = 'group';

  // Ctrl+Enter, and Enter in 其他.
  /** @param {KeyboardEvent} event */
  const isSendKey = (event) => event.key === 'Enter' && !event.isComposing && !event.shiftKey && !event.altKey
    && (event.ctrlKey || /** @type {Element} */ (event.target).matches('.other'));
  // Before the keys below: the guard sees a key first.
  const arrive = guardArrival(element, early.show, isSendKey);

  element.addEventListener('keydown', (event) => {
    // While an input method composes, Enter and Esc belong to it.
    if (event.isComposing) {
      return;
    }
    if (event.key === 'Escape' && isCounting()) {
      event.preventDefault();
      undo();
    } else if (event.key === 'Enter' && event.repeat) {
      // A held Enter must not go on to pick, or to send from the box that the pick of 其他 gave the focus.
      event.preventDefault();
    } else if (isSendKey(event)) {
      event.preventDefault();
      trySend();
    }
  });

  const isCounting = () => countdown !== null && !isSending;

  // Shows the row that belongs to the picks. The focus never falls off the card with a control that goes.
  function refresh() {
    // The log reads the card out when it comes. After that it stays silent about it: what becomes of an answer is said by
    // the app, and by it alone, whichever screens show the question.
    if (isShown) {
      element.ariaLive = 'off';
    }
    isShown = true;
    const open = cards.filter((card) => !card.isAnswered());
    const isCountingNow = isCounting();
    const needsSend = !isOneClick || isMerge || isSending || cards[0].isOther() || (open.length === 0 && !cards[0].isSettling());
    const focused = foot.contains(document.activeElement) ? document.activeElement : null;

    bar.hidden = !isCountingNow;
    row.hidden = isCountingNow;
    hint.hidden = needsSend;
    sendButton.hidden = !needsSend;
    sendButton.ariaDisabled = String(open.length > 0 || isSending);
    setText(sendButton, t(isSending ? 'ask.sending' : 'ask.send'));
    showText(missing, needsSend && open.length > 0 ? missingText(open) : null);
    showText(errorLine, isSending ? null : error);
    element.classList.toggle('sending', isSending);
    for (const card of cards) {
      card.showState(isCountingNow, isSending);
    }
    if (!isCountingNow) {
      isPointerOnBar = false;
      isFocusOnBar = false;
    }
    hold();
    tick();
    if (focused && !focused.checkVisibility()) {
      if (row.hidden || sendButton.hidden) {
        cards[0].focusTile();
      } else {
        sendButton.focus();
      }
    }
  }

  /** @param {typeof cards} open */
  function missingText(open) {
    return cards.length > 1
      ? t('ask.missingNamed', open.length, open.map((card) => card.name).join(t('ask.headerSep')))
      : t('ask.missing', open.length);
  }

  // 送出回答, 立即送出, Ctrl+Enter, and Enter in 其他. With a question left it goes there instead.
  function trySend() {
    if (isSending) {
      return;
    }
    early.clear();
    const open = cards.find((card) => !card.isAnswered());
    if (open) {
      open.focusAnswer();
      return;
    }
    send({ type: 'ask-send-now', requestId });
    showSending();
    refresh();
  }

  // The app replaces the card once the agent has the answer. A send that failed the same way again changes nothing in the
  // app and brings no message, so the card opens by itself after a while; the app sends a prompt once at most.
  function showSending() {
    isSending = true;
    clearTimeout(sendTimer);
    sendTimer = setTimeout(() => {
      isSending = false;
      refresh();
    }, REPLY_MS);
  }

  function undo() {
    if (isCounting()) {
      send({ type: 'ask-undo', requestId });
      cards[0].focusTile();
    }
  }

  // ---------- the countdown ----------

  let isPointerOnBar = false;
  let isFocusOnBar = false;
  let isHeld = false;

  // The countdown stands still while the pointer or the focus is on its bar (pause-area).
  function hold() {
    const wantsHold = isCounting() && (isPointerOnBar || isFocusOnBar);
    if (wantsHold !== isHeld) {
      isHeld = wantsHold;
      send({ type: 'ask-hold', requestId, held: isHeld });
    }
  }

  function release() {
    isPointerOnBar = false;
    isFocusOnBar = false;
    hold();
  }

  // Not pointerenter: the bar can appear under a pointer that rests where it picked, and that is no wish to pause.
  bar.addEventListener('pointermove', () => {
    isPointerOnBar = true;
    hold();
  });
  bar.addEventListener('pointerleave', () => {
    isPointerOnBar = false;
    hold();
  });
  bar.addEventListener('focusin', () => {
    isFocusOnBar = true;
    hold();
  });
  bar.addEventListener('focusout', (event) => {
    isFocusOnBar = bar.contains(/** @type {Node | null} */ (event.relatedTarget));
    hold();
  });
  const listening = new AbortController();
  window.addEventListener('blur', release, { signal: listening.signal });
  document.addEventListener('visibilitychange', () => {
    if (document.hidden) {
      release();
    }
  }, { signal: listening.signal });

  // Writes the seconds that are left, and again when the next one has passed.
  function tick() {
    clearTimeout(tickTimer);
    if (!countdown || !isCounting()) {
      return;
    }
    setText(countText, plainText(countdown.text));
    const held = countdown.heldSeconds ?? null;
    const left = held === null ? Math.max(0, Date.parse(countdown.endsAt) - Date.now()) : held * 1000;
    const seconds = Math.ceil(left / 1000);
    setText(countSeconds, held !== null ? t('ask.held', seconds) : seconds > 0 ? t('ask.sendsIn', seconds) : t('ask.sending'));
    meter.style.width = `${Math.min(100, (seconds * 100_000) / COUNTDOWN_MS)}%`;
    if (held === null && seconds > 0) {
      tickTimer = setTimeout(tick, left - (seconds - 1) * 1000 + 1);
    }
  }

  return {
    element,
    arrive,
    /** @param {EntryView} view */
    update(view) {
      const next = /** @type {AskView} */ (view.ask);
      const before = countdown;
      setText(title, next.title);
      element.ariaLabel = next.title;
      index.ariaLabel = next.title;
      if (cards.map((card, i) => card.update(next.questions[i])).includes(true) && isShown) {
        // The text before the question was completed only now, and moved the options.
        arrive();
      }
      countdown = next.countdown ?? null;
      if (!countdown !== !before) {
        // A press counted, here or on another screen.
        early.clear();
      }
      error = next.sendErrorText ?? null;
      const draft = next.questions[0].draft;
      if (error) {
        isSending = false;
        clearTimeout(sendTimer);
      } else if (before && !countdown && draft && draft.options[0] === counted) {
        // The seconds are over with the pick still there: the answer is on its way, from here or from another screen.
        showSending();
      }
      counted = countdown ? draft?.options[0] : undefined;
      refresh();
    },
    /** The card goes: what it held goes on. */
    dispose() {
      countdown = null;
      release();
      listening.abort();
      barSize.disconnect();
      clearTimeout(tickTimer);
      clearTimeout(sendTimer);
      cards.forEach((card) => card.dispose());
    },
  };
}

/**
 * The key of a button, small after its text; a screen reader gets it as the shortcut, not in the name.
 * @param {HTMLButtonElement} button
 * @param {string} text
 * @param {string} shortcut
 */
function addKey(button, text, shortcut) {
  const key = create('small', { text });
  key.ariaHidden = 'true';
  button.append(key);
  button.setAttribute('aria-keyshortcuts', shortcut);
}

/**
 * One question: a radio group (or check boxes when multiSelect) with 其他 last, and its line of the overview.
 * @param {string} requestId
 * @param {AskQuestionView} question
 * @param {number} index
 * @param {() => void} onChange
 */
function createQuestion(requestId, question, index, onChange) {
  const key = `${requestId}-${index}`;
  const content = /** @type {import('../shared/bridge.js').AskContentView} */ (question.content);
  const isMulti = question.multiSelect;
  const name = question.header || plainText(content.question);

  // What the developer picked here, and what the app said last. They differ until the app has every pick of `unanswered`.
  let pick = NO_PICK;
  let latest = NO_PICK;
  /** @type {string[]} */
  let unanswered = [];
  let replyTimer = 0;
  let isLocked = false;

  // ---------- content ----------

  const state = create('span', { class: 'state', dataId: `ask-state-${key}` });
  const head = create('div', { class: 'qh' }, create('span', { class: 'name', text: question.header }));
  if (isMulti) {
    head.append(create('span', { class: 'multi', text: t('ask.multi') }));
  }
  head.append(state);

  const cause = createLabelled('decision.cause', content.cause, `ask-cause-${key}`);
  const background = createBackground(key);
  const text = create('div', { class: 'qt', dataId: `ask-question-${key}` }, renderInline(content.question));
  text.id = `ask-q-${key}`;
  const formatHint = create('div', { class: 'note', dataId: `ask-hint-${key}` });
  showText(formatHint, content.hintText);

  const tiles = content.options.map((option, o) => createOption(option, `${key}-${o}`, isMulti, () => pickOption(o)));
  const otherButton = createPickButton(document.createTextNode(t('inbox.card.other')), `ask-other-${key}`, isMulti, pickOther);
  const other = create('input', { class: 'other', dataId: `ask-other-text-${key}` });
  other.type = 'text';
  other.placeholder = t('inbox.card.otherPlaceholder');
  other.ariaLabel = `${t('inbox.card.other')}: ${plainText(content.question)}`;
  const buttons = [...tiles.map((tile) => tile.button), otherButton];
  const options = create('div', { class: 'opts' }, ...tiles.map((tile) => tile.element),
    create('div', { class: 'tile' }, otherButton, other));
  options.role = isMulti ? 'group' : 'radiogroup';
  options.setAttribute('aria-labelledby', text.id);

  const advice = create('div', { class: 'advice', dataId: `ask-recommend-text-${key}` },
    create('b', { text: t('inbox.card.recommend') }), renderInline(content.recommendText ?? ''));
  const adviceNote = create('div', { class: 'note' });
  showText(adviceNote, content.recommendNote);
  advice.append(adviceNote);
  advice.hidden = !content.recommendText;
  const why = createLabelled('decision.why', content.why, `ask-why-${key}`);

  const element = create('div', { class: 'q', dataId: `ask-card-${key}` }, head,
    create('div', { class: 'body' }, cause, background.element, text, formatHint, options, advice, why));
  element.role = 'group';
  element.setAttribute('aria-labelledby', text.id);

  const indexMark = create('span');
  indexMark.ariaHidden = 'true';
  const indexAnswer = create('span');
  const indexRow = createButton('', `ask-index-${key}`, () => {
    element.scrollIntoView({ block: 'nearest' });
    focusAnswer();
  }, 'to');
  indexRow.append(indexMark, create('b', { text: name }), indexAnswer);

  // ---------- picks ----------

  /** @param {number} o */
  function pickOption(o) {
    if (!isMulti) {
      change({ options: [o], other: null });
    } else {
      const picked = pick.options.includes(o) ? pick.options.filter((each) => each !== o) : [...pick.options, o];
      change({ ...pick, options: picked.sort((a, b) => a - b) });
    }
  }

  // 其他 takes the focus to its box, with the text that was there before.
  function pickOther() {
    if (isLocked) {
      return;
    }
    if (isMulti && pick.other !== null) {
      change({ ...pick, other: null });
    } else {
      change({ options: isMulti ? pick.options : [], other: other.value });
      other.focus();
    }
  }

  /** @param {Pick} next */
  function change(next) {
    if (isLocked || keyOfPick(next) === keyOfPick(pick)) {
      return;
    }
    pick = next;
    unanswered.push(keyOfPick(next));
    send({ type: 'ask-pick', requestId, question: index, ...next });
    clearTimeout(replyTimer);
    replyTimer = setTimeout(() => {
      unanswered = [];
      takeLatest();
      onChange();
    }, REPLY_MS);
    show();
    onChange();
  }

  // The app's draft, but never one from before the last pick here, and never into the box that is being typed in.
  function takeLatest() {
    if (unanswered.length > 0 || isTyping()) {
      return;
    }
    const hadBoxFocus = document.activeElement === other;
    pick = latest;
    show();
    if (hadBoxFocus && other.hidden) {
      focusTile();
    }
  }

  // The box stays the active element while the developer works in another part of the app; then it follows the app.
  const isTyping = () => document.activeElement === other && document.hasFocus();

  function show() {
    buttons.forEach((button, o) => {
      button.ariaChecked = String(button === otherButton ? pick.other !== null : pick.options.includes(o));
    });
    other.hidden = pick.other === null;
    if (pick.other !== null && other.value !== pick.other) {
      other.value = pick.other;
    }
    rove();
  }

  /** @param {HTMLElement} button */
  const isChecked = (button) => button.ariaChecked === 'true';

  // A radio group is one Tab stop: the option with the focus, else the picked one, else the first.
  function rove() {
    if (!isMulti) {
      const current = buttons.find((button) => button === document.activeElement) ?? buttons.find(isChecked) ?? buttons[0];
      for (const button of buttons) {
        button.tabIndex = button === current ? 0 : -1;
      }
    }
  }

  other.addEventListener('input', (event) => {
    // What an input method composes is sent once it is done.
    if (!(/** @type {InputEvent} */ (event).isComposing)) {
      change({ ...pick, other: other.value });
    }
  });
  other.addEventListener('compositionend', () => change({ ...pick, other: other.value }));
  other.addEventListener('blur', () => {
    takeLatest();
    onChange();
  });

  options.addEventListener('focusin', rove);
  options.addEventListener('focusout', rove);
  // The arrows only move the focus; Space and Enter pick, as on every button (keyboard).
  options.addEventListener('keydown', (event) => {
    const step = { ArrowDown: 1, ArrowRight: 1, ArrowUp: -1, ArrowLeft: -1 }[event.key];
    const at = buttons.indexOf(/** @type {HTMLButtonElement} */ (event.target));
    if (step && at >= 0) {
      event.preventDefault();
      buttons[(at + step + buttons.length) % buttons.length].focus();
    }
  });

  /** 其他 counts only with its text, also beside picked options. */
  const isAnswered = () => pick.other !== null ? pick.other.trim() !== '' : pick.options.length > 0;

  function answerText() {
    const parts = pick.options.map((o) => plainText(content.options[o].label));
    return [...parts, ...(pick.other?.trim() ? [pick.other.trim()] : [])].join(t('ask.headerSep'));
  }

  // The option that is picked, or that the focus was on last.
  function focusTile() {
    (buttons.find(isChecked) ?? buttons.find((button) => button.tabIndex === 0) ?? buttons[0]).focus();
  }

  function focusAnswer() {
    if (pick.other !== null) {
      other.focus();
    } else {
      focusTile();
    }
  }

  show();
  return {
    element,
    indexRow,
    name,
    isAnswered,
    isOther: () => pick.other !== null,
    /** A pick is on its way to the app. */
    isSettling: () => unanswered.length > 0,
    focusTile,
    focusAnswer,
    /**
     * @param {AskQuestionView} view
     * @returns {boolean} True when its content above the options changed.
     */
    update(view) {
      const isMoved = background.update(view.content?.background);
      latest = view.draft ? { options: view.draft.options, other: view.draft.other ?? null } : NO_PICK;
      unanswered.splice(0, unanswered.indexOf(keyOfPick(latest)) + 1);
      takeLatest();
      return isMoved;
    },
    /**
     * @param {boolean} isCounting
     * @param {boolean} isSending
     */
    showState(isCounting, isSending) {
      const answered = isAnswered();
      setText(state, t(isCounting ? 'ask.willSendState' : answered ? 'inbox.card.picked' : 'inbox.card.waiting'));
      setText(indexMark, answered ? '✓' : '○');
      setText(indexAnswer, answered ? answerText() : t('decision.notAnswered'));
      indexRow.classList.toggle('open', !answered);
      isLocked = isSending;
      for (const button of buttons) {
        button.ariaDisabled = String(isLocked);
      }
      other.readOnly = isLocked;
    },
    dispose() {
      clearTimeout(replyTimer);
      background.dispose();
    },
  };
}

/** @param {Pick} pick */
function keyOfPick(pick) {
  return JSON.stringify([pick.options, pick.other]);
}

/**
 * A muted text after its bold word (原因, 建議理由); hidden without a text.
 * @param {string} labelKey
 * @param {string | null | undefined} text
 * @param {string} dataId
 */
function createLabelled(labelKey, text, dataId) {
  const element = create('div', { class: 'labelled', dataId }, create('b', { text: t(labelKey) }), renderInline(text ?? ''));
  element.hidden = !text;
  return element;
}

/**
 * 背景: what the agent wrote before it asked, with its tables, three lines high until it is opened (background-fallback).
 * @param {string} key
 */
function createBackground(key) {
  let shown = '';
  const box = create('div', { class: 'labelled md clamp', dataId: `ask-background-${key}` });
  box.id = `ask-background-${key}`;
  const toggle = createToggle(`ask-background-toggle-${key}`, box.id, (isOpen) => {
    box.classList.toggle('clamp', !isOpen);
    return t(isOpen ? 'decision.backgroundHide' : 'decision.backgroundShow');
  });
  const element = create('div', {}, box, toggle);
  element.hidden = true;
  // Only a text that is cut needs the toggle, and that depends on the width.
  function showCut() {
    const isFolded = toggle.ariaExpanded === 'false';
    if (isFolded) {
      toggle.hidden = box.scrollHeight <= box.clientHeight + 1;
    }
    const isCut = isFolded && !toggle.hidden;
    box.classList.toggle('cut', isCut);
    // A link that may be out of sight must be no Tab stop.
    box.querySelectorAll('a').forEach((link) => { link.tabIndex = isCut ? -1 : 0; });
  }
  let fittedWidth = 0;
  function fit() {
    // The height changes with the tables, which must not fit them again.
    if (box.clientWidth !== fittedWidth) {
      fittedWidth = box.clientWidth;
      fitTables(box);
    }
    showCut();
  }
  const observer = new ResizeObserver(fit);
  observer.observe(box);
  return {
    element,
    /**
     * @param {string | null | undefined} value
     * @returns {boolean} True when it changed.
     */
    update(value) {
      const next = value ?? '';
      if (next === shown) {
        return false;
      }
      shown = next;
      element.hidden = !next;
      const blocks = render(next);
      const label = create('b', { text: t('decision.background') });
      const first = blocks.firstElementChild;
      if (first?.matches('p')) {
        first.prepend(label);
      } else {
        blocks.prepend(create('p', {}, label));
      }
      box.replaceChildren(blocks);
      fittedWidth = 0;
      fit();
      return true;
    },
    dispose: () => observer.disconnect(),
  };
}

/**
 * Makes the tables of 背景 as wide as their place at most, by the rule of the card on the workshop (MarkdownTable): a
 * column that needs no more than an equal share of the width stays on one line, the others wrap. Words break only when
 * the table is still too wide with whole ones.
 * @param {HTMLElement} box
 */
function fitTables(box) {
  for (const table of box.querySelectorAll('table')) {
    const place = /** @type {HTMLElement} */ (table.parentElement);
    const cells = [...table.rows].flatMap((row) => [...row.cells]);
    place.classList.remove('tight');
    cells.forEach((cell) => cell.classList.remove('whole'));
    table.classList.add('natural');
    const widths = [...table.rows[0].cells].map((cell) => cell.getBoundingClientRect().width);
    table.classList.remove('natural');

    /** @type {Set<number>} */
    const whole = new Set();
    let left = place.clientWidth;
    for (const column of [...widths.keys()].sort((a, b) => widths[a] - widths[b])) {
      if (widths[column] <= left / (widths.length - whole.size)) {
        whole.add(column);
        left -= widths[column];
      }
    }
    cells.forEach((cell) => cell.classList.toggle('whole', whole.has(cell.cellIndex)));
    place.classList.toggle('tight', place.scrollWidth > place.clientWidth);
  }
}

/**
 * A link button that opens and closes something, closed at first.
 * @param {string} dataId
 * @param {string} controls The id of what it opens.
 * @param {(isOpen: boolean) => string} show Shows or hides it, and gives the button's text.
 */
function createToggle(dataId, controls, show) {
  const mark = create('span');
  mark.ariaHidden = 'true';
  const label = create('span');
  const toggle = createButton('', dataId, () => set(toggle.ariaExpanded !== 'true'), 'link');
  toggle.append(mark, label);
  toggle.setAttribute('aria-controls', controls);
  /** @param {boolean} isOpen */
  function set(isOpen) {
    toggle.ariaExpanded = String(isOpen);
    setText(mark, isOpen ? '▾ ' : '▸ ');
    setText(label, show(isOpen));
  }
  set(false);
  return toggle;
}

/**
 * The button that picks: a dot (a box when several can be picked) and the label in bold.
 * @param {Node} label
 * @param {string} dataId
 * @param {boolean} isBox
 * @param {() => void} onPick
 */
function createPickButton(label, dataId, isBox, onPick) {
  const dot = create('span', { class: 'dot' });
  dot.ariaHidden = 'true';
  const button = createButton('', dataId, onPick, isBox ? 'opt box' : 'opt');
  button.role = isBox ? 'checkbox' : 'radio';
  const labelText = create('span', { class: 'l' }, label);
  labelText.id = `${dataId}-label`;
  button.setAttribute('aria-labelledby', labelText.id);
  button.append(dot, create('span', {}, labelText));
  return button;
}

/**
 * An option as a full-width tile: label, 建議, the pros and cons or the description as written, and its preview. It is
 * named by the label and 建議, and described by the rest.
 * @param {AskOptionContentView} option
 * @param {string} key
 * @param {boolean} isBox
 * @param {() => void} onPick
 */
function createOption(option, key, isBox, onPick) {
  const button = createPickButton(renderInline(option.label, { hasLinks: false }), `ask-option-${key}`, isBox, onPick);
  const body = /** @type {HTMLElement} */ (button.lastElementChild);
  if (option.isRecommended) {
    const chip = create('span', { class: 'rec', text: t('inbox.card.recommend'), dataId: `ask-option-recommend-${key}` });
    chip.id = `ask-option-${key}-recommend`;
    body.append(chip);
    button.setAttribute('aria-labelledby', `${button.getAttribute('aria-labelledby')} ${chip.id}`);
  }

  /** @type {HTMLElement[]} */
  const details = [];
  if (option.description) {
    details.push(create('span', { class: 'd' }, renderInline(option.description, { hasLinks: false })));
    body.append(details[0]);
  }
  const sides = [
    ...(option.pros.length > 0 ? [createSide('pro', 'decision.pros', option.pros, `ask-option-pros-${key}`)] : []),
    ...(option.cons.length > 0 ? [createSide('con', 'decision.cons', option.cons, `ask-option-cons-${key}`)] : []),
  ];
  if (sides.length > 0) {
    body.append(create('span', { class: 'sides' }, ...sides));
    details.push(...sides);
  }
  details.forEach((detail, i) => { detail.id = `ask-option-${key}-detail-${i}`; });
  if (details.length > 0) {
    button.setAttribute('aria-describedby', details.map((detail) => detail.id).join(' '));
  }

  const element = create('div', { class: 'tile' }, button);
  if (option.preview) {
    const preview = create('pre', { text: option.preview, dataId: `ask-option-preview-${key}` });
    preview.id = `ask-option-preview-${key}`;
    // It scrolls, so the keyboard must reach it.
    preview.tabIndex = 0;
    preview.role = 'group';
    preview.ariaLabel = `${t('decision.preview')} · ${plainText(option.label)}`;
    element.append(createToggle(`ask-option-evidence-${key}`, preview.id, (isOpen) => {
      preview.hidden = !isOpen;
      return t('decision.preview');
    }), preview);
  }
  return { element, button };
}

/**
 * 優點 or 缺點 with its items, one per line.
 * @param {'pro' | 'con'} side
 * @param {string} labelKey
 * @param {string[]} items
 * @param {string} dataId
 */
function createSide(side, labelKey, items, dataId) {
  return create('span', { class: side, dataId }, create('em', { text: t(labelKey) }),
    create('span', {}, ...items.map((item) => create('span', { class: 'item' }, renderInline(item, { hasLinks: false })))));
}
