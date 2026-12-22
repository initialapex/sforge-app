// @ts-check
// The entries of the conversation: one element per entry, updated in place.
import { send, t } from '../shared/bridge.js';
import { createCopyButton, setCopy } from './copy.js';
import { create, createButton, setText, showText } from './dom.js';
import { renderInto } from './markdown.js';

/** @typedef {import('../shared/bridge.js').EntryView} EntryView */
/** @typedef {import('../shared/bridge.js').PermissionView} PermissionView */
/** @typedef {import('../shared/bridge.js').AskView} AskView */
/** @typedef {import('../shared/bridge.js').AskQuestionView} AskQuestionView */
/** @typedef {{ element: HTMLElement, update(view: EntryView): void }} Shown */

/** @type {Record<import('../shared/bridge.js').EntryKind, (view: EntryView) => Shown>} */
const KINDS = { me, agent, tool, permission, ask, answered, line, failure };

/**
 * The element of a new entry.
 * @param {EntryView} view
 * @returns {Shown & { key: string }}
 */
export function createEntry(view) {
  const shown = KINDS[view.kind](view);
  shown.element.dataset.id = view.dataId ?? (view.kind === 'ask' && view.ask ? `ask-${view.ask.requestId}` : `entry-${view.id}`);
  shown.element.dataset.entry = String(view.id);
  shown.element.dataset.kind = view.kind;
  shown.update(view);
  return { ...shown, key: keyOf(view) };
}

/**
 * An entry is updated in place while its key stays the same; a new kind or another prompt needs a new element.
 * @param {EntryView} view
 */
export function keyOf(view) {
  return `${view.kind} ${view.permission?.requestId ?? view.ask?.requestId ?? ''}`;
}

// A developer's message longer than this collapses (collapse-when, collapse-chars).
const MAX_LINES = 6;
const MAX_CHARS = 400;

/** @type {WeakMap<Element, () => void>} */
const measures = new WeakMap();

// One observer for every own message: it measures a message once it is laid out and again when its width may change.
const meObserver = new ResizeObserver((records) => {
  for (const record of records) {
    measures.get(record.target)?.();
  }
});

/**
 * The developer's message. A long one shows its first lines, the count, and 顯示全部; the text stays plain text.
 * @param {EntryView} first
 * @returns {Shown}
 */
function me(first) {
  const text = create('div', { class: 'txt' });
  text.id = `me-text-${first.id}`;
  const size = create('span', { class: 'size' });
  const toggle = createButton('', `me-toggle-${first.id}`, onToggle, 'link');
  toggle.setAttribute('aria-controls', text.id);
  const more = create('div', { class: 'more' }, size, toggle);
  const copy = createCopyButton(`me-copy-${first.id}`);
  const element = create('div', { class: 'ev-me' }, copy, text, more);

  let full = '';
  /** @type {string[]} Code points, so a cut never splits a character. */
  let chars = [];
  let isLong = false;
  let isExpanded = false;
  // The width of the stream the last measure saw; a change of the message's own size alone does not measure again.
  let measuredWidth = -1;

  /**
   * Counts the displayed lines of the whole text at the current width.
   * @param {boolean} [isForced] Measure even when the width is the same (the text changed).
   */
  function measure(isForced = false) {
    const width = element.isConnected ? element.parentElement?.getBoundingClientRect().width ?? 0 : 0;
    if (width === 0 || (!isForced && width === measuredWidth)) {
      return;
    }
    measuredWidth = width;
    element.classList.remove('collapsed');
    setText(text, full);
    const style = getComputedStyle(text);
    const lineHeight = parseFloat(style.lineHeight) || parseFloat(style.fontSize) * 1.6;
    const lines = Math.round(text.getBoundingClientRect().height / lineHeight);
    isLong = chars.length > MAX_CHARS || lines > MAX_LINES;
    show();
  }

  function show() {
    const isCollapsed = isLong && !isExpanded;
    element.classList.toggle('collapsed', isCollapsed);
    setText(text, isCollapsed && chars.length > MAX_CHARS ? `${chars.slice(0, MAX_CHARS).join('')}…` : full);
    more.hidden = !isLong;
    size.hidden = !isCollapsed;
    const count = chars.length.toLocaleString();
    setText(size, t('chat.me.chars', count));
    if (isLong) {
      setCopy(copy, full, 'wholeMessage', count);
    } else {
      setCopy(copy, full, 'message');
    }
    setText(toggle, t(isExpanded ? 'chat.me.collapse' : 'chat.me.showAll'));
    toggle.ariaExpanded = String(isExpanded);
  }

  // The message's top stays where it was; a top above the view comes to the view's top.
  function onToggle() {
    const scroller = element.closest('.stream');
    const before = element.getBoundingClientRect().top;
    isExpanded = !isExpanded;
    show();
    if (scroller) {
      const viewTop = scroller.getBoundingClientRect().top;
      scroller.scrollTop += element.getBoundingClientRect().top - Math.max(before, viewTop);
    }
  }

  measures.set(element, () => {
    // The page drops a message for good once it leaves a conversation it was shown in.
    if (!element.isConnected && measuredWidth !== -1) {
      meObserver.unobserve(element);
      return;
    }
    measure();
  });
  meObserver.observe(element);

  return {
    element,
    update(view) {
      if (view.text === full) {
        return;
      }
      full = view.text;
      chars = Array.from(full);
      // Until it is laid out only the character rule is known; the observer measures the lines then.
      isLong = chars.length > MAX_CHARS;
      show();
      measure(true);
    },
  };
}

/**
 * @param {EntryView} first
 * @returns {Shown}
 */
function agent(first) {
  const body = create('div', { class: 'md' });
  const element = create('div', { class: 'ev-agent' }, create('span', { class: 'who', text: t('chat.who') }), body);
  let shown = '';
  return {
    element,
    update(view) {
      if (view.text !== shown) {
        shown = view.text;
        renderInto(body, shown, first.id);
      }
    },
  };
}

/**
 * One line; the button opens the output below it when there is one. Each has its own copy button beside it.
 * @param {EntryView} first
 * @returns {Shown}
 */
function tool(first) {
  const mark = create('span', { class: 'mark' });
  mark.ariaHidden = 'true';
  const call = create('span', { class: 'call' });
  const result = create('span');
  const output = create('pre', { dataId: `tool-output-${first.id}` });
  output.id = `tool-output-${first.id}`;
  output.role = 'group';
  output.ariaLabel = t('chat.toolOutput');
  const copyCall = createCopyButton(`tool-copy-${first.id}`);
  const copyOutput = createCopyButton(`tool-output-copy-${first.id}`);
  const outputBox = create('div', { class: 'out withcp' }, output, copyOutput);
  let isOpen = false;

  const toggle = createButton('', `tool-toggle-${first.id}`, () => {
    isOpen = !isOpen;
    showOpen();
  }, 'toggle');
  toggle.append(mark, call, result);

  function showOpen() {
    const hasOutput = !toggle.disabled;
    outputBox.hidden = !(hasOutput && isOpen);
    toggle.ariaExpanded = hasOutput ? String(isOpen) : null;
    mark.textContent = !hasOutput ? '·' : isOpen ? '▾' : '▸';
  }

  return {
    element: create('div', { class: 'ev-tool' }, create('div', { class: 'line withcp' }, toggle, copyCall), outputBox),
    update(view) {
      setText(call, view.text);
      call.title = view.text;
      setText(result, view.result ?? '');
      result.className = `res ${view.tone ?? ''}`;
      setText(output, view.detail ?? '');
      setCopy(copyCall, view.argument, view.isCommand ? 'command' : 'argument');
      setCopy(copyOutput, view.detail, view.isDetailCut ? 'outputCut' : 'output');
      toggle.disabled = !view.detail;
      showOpen();
    },
  };
}

/**
 * The inbox's permission card. Risky: allow, then 拒絕… as the default; normal: 拒絕…, 這段 session 都允許 <rule> when
 * the prompt offers a rule, then allow once as the default.
 * @param {EntryView} first
 * @returns {Shown}
 */
function permission(first) {
  const { requestId, isDenyDefault, isRisky, allowSessionLabel, sessionRuleText } = /** @type {PermissionView} */ (first.permission);
  const plain = 'btn small';
  const primary = 'btn small pri';
  let isAnswered = false;

  const allowButton = createButton('', `perm-allow-${requestId}`, () => answer(true, null), isDenyDefault ? plain : primary);
  const sessionButton = allowSessionLabel && sessionRuleText && !isRisky
    ? createSessionButton(requestId, allowSessionLabel, sessionRuleText, () => answer(true, null, true))
    : null;
  const denyButton = createButton(t('inbox.permission.deny'), `perm-deny-${requestId}`, () => showDenial(true), isDenyDefault ? primary : plain);
  (isDenyDefault ? denyButton : allowButton).dataset.default = '';
  const buttons = isDenyDefault ? [allowButton, denyButton] : [denyButton, ...(sessionButton ? [sessionButton] : []), allowButton];
  const choice = create('div', { class: 'a' }, ...buttons);

  const reason = create('input', { dataId: `perm-reason-${requestId}` });
  reason.type = 'text';
  reason.placeholder = t('inbox.permission.denyPlaceholder');
  reason.ariaLabel = reason.placeholder;
  const denial = create('div', { class: 'a' }, reason,
    createButton(t('inbox.permission.denyCancel'), `perm-deny-cancel-${requestId}`, () => showDenial(false)),
    createButton(t('inbox.permission.denyConfirm'), `perm-deny-confirm-${requestId}`, confirmDenial, primary));
  denial.hidden = true;
  denial.addEventListener('keydown', (event) => {
    // While an input method composes, Enter and Esc belong to it.
    if (event.isComposing) {
      return;
    }
    if (event.key === 'Escape') {
      event.preventDefault();
      showDenial(false);
    } else if (event.key === 'Enter' && event.target === reason) {
      event.preventDefault();
      confirmDenial();
    }
  });

  const kind = create('b');
  const call = create('span');
  const command = create('code');
  const copy = createCopyButton(`perm-copy-${requestId}`);
  const commandBox = create('div', { class: 'cmd withcp' }, command, copy);
  const why = create('p', { class: 'r' });
  const card = create('div', { dataId: `perm-${requestId}` }, kind, call, commandBox, why, choice, denial);
  card.role = 'group';

  /** @param {boolean} isShown */
  function showDenial(isShown) {
    if (!isAnswered) {
      choice.hidden = isShown;
      denial.hidden = !isShown;
      (isShown ? reason : denyButton).focus();
    }
  }

  function confirmDenial() {
    answer(false, reason.value.trim() || null);
  }

  /**
   * The app replaces the card by the answer's line. Copying is no answer and stays possible until then.
   * @param {boolean} allow
   * @param {string | null} text
   * @param {boolean} [forSession] 這段 session 都允許: allow and add the card's rule for the session.
   */
  function answer(allow, text, forSession = false) {
    if (!isAnswered) {
      isAnswered = true;
      for (const control of card.querySelectorAll('button:not(.cp)')) {
        control.ariaDisabled = 'true';
      }
      send({ type: 'answer', requestId, allow, reason: text, forSession });
    }
  }

  return {
    element: create('div', { class: isRisky ? 'ev-perm warn' : 'ev-perm' }, card),
    update(view) {
      const prompt = /** @type {PermissionView} */ (view.permission);
      card.ariaLabel = prompt.kindText;
      setText(kind, prompt.kindText);
      setText(call, prompt.toolText);
      setText(command, prompt.commandText);
      setCopy(copy, prompt.commandText, prompt.isCommand ? 'command' : 'argument');
      commandBox.hidden = !prompt.commandText;
      showText(why, prompt.reasonText);
      setText(allowButton, prompt.allowLabel);
    },
  };
}

/**
 * 這段 session 都允許 with the rule in monospace; a long rule is cut with …, the full text is the tooltip and the name.
 * @param {string} requestId
 * @param {string} label The whole text, ending with the rule.
 * @param {string} rule
 * @param {() => void} onClick
 */
function createSessionButton(requestId, label, rule, onClick) {
  const prefix = label.endsWith(rule) ? label.slice(0, label.length - rule.length).trimEnd() : label;
  const button = createButton(prefix, `perm-allow-session-${requestId}`, onClick, 'btn small session');
  button.append(' ', create('code', { class: 'rule', text: rule }));
  button.title = label;
  button.ariaLabel = label;
  return button;
}

/**
 * AskUserQuestion's question card (mockup ask-card-v1): per question the options as tiles and 其他 with a text box,
 * then one 送出回答 that waits until every question has an answer. The app replaces the card once it is answered.
 * @param {EntryView} first
 * @returns {Shown}
 */
function ask(first) {
  const { requestId, questions } = /** @type {AskView} */ (first.ask);
  const title = create('b', { dataId: `ask-title-${requestId}` });
  const shownQuestions = questions.map((question, index) => createQuestion(requestId, question, index, refresh));
  const missing = create('span', { class: 'missing', dataId: `ask-missing-${requestId}` });
  missing.role = 'status';
  const sendButton = createButton(t('ask.send'), `ask-send-${requestId}`, trySend, 'btn small pri');
  const element = create('div', { class: 'ev-ask' }, title, ...shownQuestions.map((shown) => shown.element),
    create('div', { class: 'a' }, missing, sendButton));
  element.role = 'group';
  let isSent = false;

  // Enter anywhere in the card sends; while an input method composes, Enter belongs to it.
  element.addEventListener('keydown', (event) => {
    if (event.key === 'Enter' && !event.isComposing && !event.shiftKey && !event.ctrlKey && !event.altKey) {
      event.preventDefault();
      trySend();
    }
  });

  function refresh() {
    const count = shownQuestions.filter((shown) => !shown.isAnswered()).length;
    showText(missing, count > 0 && !isSent ? t('ask.missing', count) : null);
    sendButton.ariaDisabled = String(count > 0 || isSent);
  }

  // Before every question has an answer, 送出回答 takes the developer to the first one without.
  function trySend() {
    if (isSent) {
      return;
    }
    const open = shownQuestions.find((shown) => !shown.isAnswered());
    if (open) {
      open.focusAnswer();
      return;
    }
    isSent = true;
    send({ type: 'ask-answer', requestId, answers: shownQuestions.map((shown) => shown.answer()) });
    element.classList.add('sending');
    setText(sendButton, t('ask.sending'));
    for (const shown of shownQuestions) {
      shown.disable();
    }
    refresh();
  }

  refresh();
  return {
    element,
    update(view) {
      const text = view.ask?.title ?? '';
      setText(title, text);
      element.ariaLabel = text;
    },
  };
}

/**
 * One question of the card: a radio group (or check boxes when multiSelect) with 其他 last.
 * @param {string} requestId
 * @param {AskQuestionView} question
 * @param {number} index
 * @param {() => void} onChange
 */
function createQuestion(requestId, question, index, onChange) {
  const isMulti = question.multiSelect;
  const role = isMulti ? 'checkbox' : 'radio';
  const questionText = create('span', { class: 'qt', text: question.question, dataId: `ask-question-${requestId}-${index}` });
  questionText.id = `ask-q-${requestId}-${index}`;
  const head = create('div', { class: 'qh' });
  if (question.header) {
    head.append(create('span', { class: 'chiph', text: question.header }));
  }
  head.append(questionText);
  if (isMulti) {
    head.append(create('span', { class: 'multi', text: t('ask.multi') }));
  }

  const tiles = question.options.map((option, o) =>
    createTile(option.label, option.description, `ask-option-${requestId}-${index}-${o}`, role, isMulti));
  const otherTile = createTile(t('inbox.card.other'), null, `ask-other-${requestId}-${index}`, role, isMulti);
  const all = [...tiles, otherTile];
  const options = create('div', { class: 'opts' }, ...all);
  options.role = isMulti ? 'group' : 'radiogroup';
  options.setAttribute('aria-labelledby', questionText.id);

  const other = create('input', { class: 'other', dataId: `ask-other-text-${requestId}-${index}` });
  other.type = 'text';
  other.placeholder = t('inbox.card.otherPlaceholder');
  other.ariaLabel = `${t('inbox.card.other')}: ${question.question}`;
  other.hidden = true;
  other.addEventListener('input', onChange);

  let isDisabled = false;

  /** @param {HTMLElement} tile */
  const isChecked = (tile) => tile.ariaChecked === 'true';

  /**
   * @param {HTMLElement} tile
   * @param {boolean} focusesOther 其他 takes the focus to its text box, except while arrow keys walk the group.
   */
  function pick(tile, focusesOther) {
    if (isDisabled) {
      return;
    }
    if (isMulti) {
      tile.ariaChecked = String(!isChecked(tile));
    } else {
      for (const each of all) {
        each.ariaChecked = String(each === tile);
      }
    }
    const wasHidden = other.hidden;
    other.hidden = !isChecked(otherTile);
    if (!other.hidden && wasHidden && focusesOther) {
      other.focus();
    }
    rove();
    onChange();
  }

  // A radio group is one Tab stop: the picked tile, or the first one.
  function rove() {
    if (!isMulti) {
      const current = all.find(isChecked) ?? all[0];
      for (const each of all) {
        each.tabIndex = each === current ? 0 : -1;
      }
    }
  }

  for (const tile of all) {
    tile.addEventListener('click', () => pick(tile, true));
  }
  if (!isMulti) {
    options.addEventListener('keydown', (event) => {
      const step = { ArrowDown: 1, ArrowRight: 1, ArrowUp: -1, ArrowLeft: -1 }[event.key];
      const at = all.indexOf(/** @type {HTMLButtonElement} */ (event.target));
      if (!step || at < 0) {
        return;
      }
      event.preventDefault();
      const next = all[(at + step + all.length) % all.length];
      next.focus();
      pick(next, false);
    });
  }
  rove();

  return {
    element: create('div', { class: 'q' }, head, options, other),
    /** 其他 counts only with its text. */
    isAnswered() {
      return isChecked(otherTile) ? other.value.trim() !== '' : tiles.some(isChecked);
    },
    answer() {
      return {
        picked: question.options.filter((_, o) => isChecked(tiles[o])).map((option) => option.label),
        other: isChecked(otherTile) ? other.value.trim() : null,
      };
    },
    focusAnswer() {
      (isChecked(otherTile) ? other : all.find(isChecked) ?? all[0]).focus();
    },
    disable() {
      isDisabled = true;
      for (const each of all) {
        each.ariaDisabled = 'true';
      }
      other.readOnly = true;
      other.ariaDisabled = 'true';
    },
  };
}

/**
 * A full-width option tile: the dot (a box when multiSelect), the label in bold, the description under it.
 * @param {string} label
 * @param {string | null | undefined} description
 * @param {string} dataId
 * @param {'radio' | 'checkbox'} role
 * @param {boolean} isBox
 */
function createTile(label, description, dataId, role, isBox) {
  const dot = create('span', { class: 'dot' });
  dot.ariaHidden = 'true';
  const tile = createButton('', dataId, () => {}, isBox ? 'opt box' : 'opt');
  tile.role = role;
  tile.ariaChecked = 'false';
  tile.append(dot, create('span', { class: 'l', text: label }));
  if (description) {
    tile.append(create('span', { class: 'd', text: description }));
  }
  return tile;
}

/**
 * The summary that replaces an answered question card: 你回答了, then header -> answer per question.
 * @returns {Shown}
 */
function answered() {
  const label = create('span', { class: 'k' });
  const list = create('dl');
  return {
    element: create('div', { class: 'ev-asked' }, label, list),
    update(view) {
      setText(label, view.ask?.title || t('chat.ask.answered'));
      list.replaceChildren(...(view.ask?.questions ?? []).flatMap((question) => [
        create('dt', { text: question.header || question.question }),
        create('dd', { text: question.answer ?? '' }),
      ]));
    },
  };
}

/** @returns {Shown} */
function line() {
  const element = create('div', { class: 'ev-done' });
  return { element, update: (view) => showTimed(element, view) };
}

/**
 * @param {EntryView} first
 * @returns {Shown}
 */
function failure(first) {
  const text = create('p');
  const detail = create('pre');
  const copy = createCopyButton(`failure-copy-${first.id}`);
  const detailBox = create('div', { class: 'withcp' }, detail, copy);
  return {
    element: create('div', { class: 'ev-fail' }, text, detailBox),
    update(view) {
      showTimed(text, view);
      setText(detail, view.detail ?? '');
      setCopy(copy, view.detail, 'error');
      detailBox.hidden = !view.detail;
    },
  };
}

/**
 * The text, with the relative time after it when the entry has one; refreshTimes keeps it current.
 * @param {HTMLElement} element
 * @param {EntryView} view
 */
function showTimed(element, view) {
  element.dataset.text = view.text;
  if (view.at) {
    element.dataset.at = view.at;
  } else {
    delete element.dataset.at;
  }
  writeTimed(element);
}

/** @param {HTMLElement} element */
function writeTimed(element) {
  const { text = '', at } = element.dataset;
  setText(element, at ? `${text} · ${relativeTime(at)}` : text);
}

/** @param {HTMLElement} root */
export function refreshTimes(root) {
  for (const element of root.querySelectorAll('[data-at]')) {
    writeTimed(/** @type {HTMLElement} */ (element));
  }
}

/**
 * The same steps as the workspace list.
 * @param {string} at
 */
function relativeTime(at) {
  const minutes = Math.floor((Date.now() - Date.parse(at)) / 60_000);
  return minutes < 1 ? t('time.justNow')
    : minutes < 60 ? t('time.minutes', minutes)
      : minutes < 24 * 60 ? t('time.hours', Math.floor(minutes / 60))
        : t('time.days', Math.floor(minutes / (24 * 60)));
}
