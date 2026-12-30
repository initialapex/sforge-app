// @ts-check
// The entries of the conversation: one element per entry, updated in place.
import { send, t } from '../shared/bridge.js';
import { createEarlyHint, guardArrival } from './arrival.js';
import { ask } from './ask.js';
import { createCopyButton, createCopyTextButton, setCopy } from './copy.js';
import { create, createButton, setText, showText } from './dom.js';
import { plainText, renderInline, renderInto } from './markdown.js';

/** @typedef {import('../shared/bridge.js').EntryView} EntryView */
/** @typedef {import('../shared/bridge.js').PermissionView} PermissionView */
/** @typedef {import('../shared/bridge.js').AskView} AskView */
/** @typedef {import('../shared/bridge.js').AskQuestionView} AskQuestionView */
/** @typedef {import('../shared/bridge.js').SentMentionView} SentMentionView */
/** @typedef {import('../shared/bridge.js').SentAttachmentView} SentAttachmentView */
/**
 * An entry's element. `focus` puts the focus where reading the card starts; `arrive` says that the card appeared or moved
 * by itself (arrival.js); `dispose` is for what goes on without the element.
 * @typedef {{ element: HTMLElement, update(view: EntryView): void, focus?(): void, arrive?(): void, dispose?(): void }} Shown
 */

/** @type {Record<import('../shared/bridge.js').EntryKind, (view: EntryView) => Shown>} */
const KINDS = { me, agent, tool, permission, ask, answered, line, failure, output };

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
  return `${view.kind} ${view.permission?.requestId ?? view.ask?.requestId ?? view.agent?.id ?? ''}`;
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
  const sent = create('div', { class: 'sent' });
  const element = create('div', { class: 'ev-me' }, copy, text, more, sent);
  if (first.senderText) {
    // What an agent was told is not the developer's.
    element.classList.add('brief');
    element.prepend(create('small', { text: first.senderText }));
  }

  let full = '';
  let whole = '';
  /** @type {SentMentionView[]} */
  let mentions = [];
  /** @type {string[]} Code points, so a cut never splits a character. */
  let chars = [];
  let isShown = false;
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
    showMessage(full);
    const style = getComputedStyle(text);
    const lineHeight = parseFloat(style.lineHeight) || parseFloat(style.fontSize) * 1.6;
    const lines = Math.round(text.getBoundingClientRect().height / lineHeight);
    isLong = chars.length > MAX_CHARS || lines > MAX_LINES;
    show();
  }

  /**
   * Writes the start of the message with its marked files as buttons; a mark that the cut splits stays text.
   * @param {string} shown
   * @param {string} [end]
   */
  function showMessage(shown, end = '') {
    if (text.textContent === shown + end) {
      return;
    }
    const nodes = [];
    let at = 0;
    for (const [index, { start, length, part }] of mentions.entries()) {
      if (start + length > shown.length) {
        break;
      }
      const mark = createButton(shown.slice(start, start + length), `me-mention-${first.id}-${index + 1}`, () => send({ type: 'open-sent', part }), 'mark');
      mark.title = t('chat.mention.show');
      nodes.push(shown.slice(at, start), mark);
      at = start + length;
    }
    text.replaceChildren(...nodes, shown.slice(at) + end);
  }

  function show() {
    const isCollapsed = isLong && !isExpanded;
    element.classList.toggle('collapsed', isCollapsed);
    if (isCollapsed && chars.length > MAX_CHARS) {
      const cut = chars.slice(0, MAX_CHARS).join('');
      showMessage(cut, '…');
    } else {
      showMessage(full);
    }
    more.hidden = !isLong;
    size.hidden = !isCollapsed;
    const count = chars.length.toLocaleString();
    setText(size, t('chat.me.chars', count));
    if (isLong) {
      setCopy(copy, whole, 'wholeMessage', count);
    } else {
      setCopy(copy, whole, 'message');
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
      // The first call may bring no text: a message can be attachments only.
      if (isShown && view.text === full) {
        return;
      }
      isShown = true;
      full = view.text;
      whole = view.whole ?? full;
      mentions = view.mentions ?? [];
      text.hidden = full === '';
      sent.replaceChildren(...(view.attachments ?? []).map((a, i) => createAttachment(a, `me-attachment-${first.id}-${i + 1}`)));
      sent.hidden = !view.attachments;
      chars = Array.from(full);
      // Until it is laid out only the character rule is known; the observer measures the lines then.
      isLong = chars.length > MAX_CHARS;
      show();
      measure(true);
    },
  };
}

/**
 * What was attached to a sent message: a small picture, which a click opens, or a name, which a click shows in File Explorer.
 * @param {SentAttachmentView} view
 * @param {string} dataId
 * @returns {HTMLElement}
 */
function createAttachment({ part, name, folder, tip, isPicture, isMissing }, dataId) {
  const gone = () => create('span', { class: 'shot gone', text: t('chat.attachment.gone'), dataId });
  if (isMissing) {
    return gone();
  }
  const button = createButton('', dataId, () => send({ type: 'open-sent', part }), isPicture ? 'shot' : 'fchip');
  button.title = tip;
  if (isPicture) {
    const picture = create('img');
    picture.alt = tip;
    picture.src = `/sent/${part}`;
    picture.addEventListener('error', () => button.replaceWith(gone()));
    button.append(picture);
  } else {
    button.append(create('span', { text: name }), create('small', { text: folder }));
  }
  return button;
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
  if (first.agent) {
    return agentRow(first.agent);
  }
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
 * The row of an agent or a background command: what became of it, and the way to its own conversation.
 * @param {import('../shared/bridge.js').AgentLinkView} first
 * @returns {Shown}
 */
function agentRow({ id }) {
  const text = create('span', { class: 'txt' });
  const link = createButton('', `card-${id}`, () => send({ type: 'show-agent', agentId: id }), 'link');
  return {
    element: create('div', { class: 'ev-started' }, text, link),
    update(view) {
      const name = view.agentName ?? '';
      const at = name ? view.text.indexOf(name) : -1;
      text.replaceChildren(...(at < 0 ? [view.text] : [view.text.slice(0, at), create('b', { text: name }), view.text.slice(at + name.length)]));
      text.classList.toggle('bad', view.tone === 'bad');
      setText(link, view.agent?.linkText ?? '');
      // Several rows have the same word: a screen reader hears whose it is.
      link.ariaLabel = `${view.agent?.linkText ?? ''} ${view.text}`;
    },
  };
}

/**
 * What a background command has written.
 * @param {EntryView} first
 * @returns {Shown}
 */
function output(first) {
  const cut = create('div', { class: 'ev-done', text: t('chat.agent.cut') });
  const text = create('pre');
  const copy = createCopyButton(`output-copy-${first.id}`);
  return {
    element: create('div', { class: 'ev-output' }, cut, create('div', { class: 'withcp' }, text, copy)),
    update(view) {
      cut.hidden = !view.isDetailCut;
      setText(text, view.text);
      setCopy(copy, view.text, view.isDetailCut ? 'outputCut' : 'output');
    },
  };
}

// A permission card's content is at most twelve lines high until 顯示全部, one field of it six (content-layout). The fold
// ends below a line, so a text that is only its lower padding higher is not cut.
const PADDING = 7;
const CONTENT_HEIGHT = PADDING + 12 * 18;
const FIELD_HEIGHT = 6 * 18;
const SIGNS = { removed: '−', added: '+', same: '' };

/**
 * The inbox's permission card, in one order: the kind, why to be careful, what the call does, the agent's own words, the
 * buttons. Risky: allow, then 拒絕… as the default; normal: 拒絕…, 這段 session 都允許 <rule> when the prompt offers a rule,
 * then allow once as the default; a tool guard did not check has no default. A refused answer leaves 關閉 only.
 * @param {EntryView} first
 * @returns {Shown}
 */
function permission(first) {
  const prompt = /** @type {PermissionView} */ (first.permission);
  const { requestId, isDenyDefault, isRisky, isUnchecked, allowSessionLabel, sessionRuleText } = prompt;
  const plain = 'btn small';
  const primary = 'btn small pri';
  let isAnswered = false;
  let isRefused = false;

  /** @param {string} name */
  const id = (name) => `perm-${name}-${requestId}`;

  const allowButton = createButton(prompt.allowLabel, id('allow'), () => answer(true, null), isDenyDefault || isUnchecked ? plain : primary);
  const sessionButton = allowSessionLabel && sessionRuleText && !isRisky
    ? createSessionButton(requestId, allowSessionLabel, sessionRuleText, () => answer(true, null, true))
    : null;
  const denyButton = createButton(t('inbox.permission.deny'), id('deny'), () => showDenial(true), isDenyDefault ? primary : plain);
  if (!isUnchecked) {
    (isDenyDefault ? denyButton : allowButton).dataset.default = '';
  }
  const buttons = isDenyDefault ? [allowButton, denyButton] : [denyButton, ...(sessionButton ? [sessionButton] : []), allowButton];
  const choice = create('div', { class: 'a' }, ...buttons);

  const reason = create('input', { dataId: id('reason') });
  reason.type = 'text';
  reason.placeholder = t('inbox.permission.denyPlaceholder');
  reason.ariaLabel = reason.placeholder;
  reason.value = prompt.denyReason ?? '';
  /** @type {string | null} What was typed here and the app has not told back yet: what it tells before that is older. */
  let typed = null;
  reason.addEventListener('input', () => {
    typed = reason.value;
    send({ type: 'deny-reason', requestId, reason: typed });
  });
  const denial = create('div', { class: 'a' }, reason,
    createButton(t('inbox.permission.denyCancel'), id('deny-cancel'), () => showDenial(false)),
    createButton(t('inbox.permission.denyConfirm'), id('deny-confirm'), confirmDenial, primary));
  // What was begun, here or on another screen, shows, not only the button that leads to it.
  denial.hidden = !prompt.denyReason;
  choice.hidden = !denial.hidden;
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

  const sendError = create('span', { class: 'err', dataId: id('send-error') });
  sendError.role = 'alert';
  const closeButton = createButton(t('inbox.permission.close'), id('close'), () => send({ type: 'dismiss-permission', requestId }), primary);
  const refusal = create('div', { class: 'a' }, sendError, closeButton);
  refusal.hidden = true;

  const hint = create('p', { class: 'hint', dataId: id('hint') });
  hint.role = 'status';
  hint.hidden = true;

  const kind = create('b', { dataId: id('kind') });
  kind.id = id('kind');
  const head = create('div', { class: 'ph' }, kind);
  if (isUnchecked) {
    head.append(create('span', { class: 'unchecked', text: t('inbox.permission.unchecked'), dataId: id('unchecked') }));
  }
  const why = createWhy(prompt, id('why'));
  const content = createContent(prompt, id);
  const body = create('div', { class: 'pb' }, why, content.element);
  const describedBy = why.hidden ? [] : [why.id];
  if (prompt.descriptionText) {
    const said = create('p', { class: 'said' },
      create('span', { class: 'k', text: t('inbox.permission.description') }), ' ',
      create('span', { text: prompt.descriptionText, dataId: id('description') }));
    said.id = id('said');
    describedBy.push(said.id);
    body.append(said);
  }

  const card = create('div', { dataId: `perm-${requestId}` }, head, body, refusal, choice, denial, hint);
  card.role = 'group';
  card.setAttribute('aria-labelledby', `${kind.id} ${content.nameId}`);
  if (describedBy.length > 0) {
    card.setAttribute('aria-describedby', describedBy.join(' '));
  }
  if (!why.hidden) {
    for (const button of buttons) {
      button.setAttribute('aria-describedby', why.id);
    }
  }
  const element = create('div', { class: 'ev-perm' }, card);
  const arrive = guardArrival(card, () => {
    // The buttons must stay where the next press comes, or it presses another one. Below them the hint moves nothing, but
    // at the end of a list that scrolls it would be out of sight: there it goes above them, and the list scrolls by its height.
    const list = element.closest('#stream');
    if (!hint.hidden || !list) {
      return;
    }
    const isAtEnd = list.scrollHeight > list.clientHeight && list.scrollHeight - list.scrollTop - list.clientHeight < 40;
    const row = [refusal, denial].find((shown) => !shown.hidden) ?? choice;
    const before = row.offsetTop;
    if (isAtEnd) {
      body.after(hint);
    } else {
      card.append(hint);
    }
    element.dispatchEvent(new CustomEvent('keep-place', { bubbles: true }));
    showText(hint, t('inbox.permission.early'));
    list.scrollTop += row.offsetTop - before;
  });
  if (sessionButton) {
    placeSession(choice, sessionButton);
  }

  /** @param {boolean} isShown */
  function showDenial(isShown) {
    if (!isAnswered) {
      showText(hint, null);
      choice.hidden = isShown;
      denial.hidden = !isShown;
      (isShown ? reason : denyButton).focus();
    }
  }

  function confirmDenial() {
    answer(false, reason.value.trim() || null);
  }

  /**
   * The app replaces the card by the answer's line. Copying and reading are no answer and stay possible until then.
   * @param {boolean} allow
   * @param {string | null} text
   * @param {boolean} [forSession] 這段 session 都允許: allow and add the card's rule for the session.
   */
  function answer(allow, text, forSession = false) {
    if (!isAnswered) {
      isAnswered = true;
      showText(hint, null);
      for (const control of card.querySelectorAll('.a button')) {
        control.ariaDisabled = 'true';
      }
      send({ type: 'answer', requestId, allow, reason: text, forSession });
    }
  }

  /** The prompt was gone before the answer came: only 關閉 is left. */
  function showRefusal() {
    const hadFocus = card.contains(document.activeElement);
    isAnswered = true;
    choice.hidden = denial.hidden = why.hidden = true;
    head.querySelector('.unchecked')?.remove();
    showText(hint, null);
    refusal.hidden = false;
    closeButton.ariaDisabled = null;
    card.removeAttribute('aria-describedby');
    if (hadFocus) {
      closeButton.focus();
    }
  }

  return {
    element,
    arrive,
    focus() {
      (isRefused ? closeButton : !denial.hidden ? reason : isUnchecked ? content.focusTarget : denyButton).focus();
    },
    update(view) {
      const next = /** @type {PermissionView} */ (view.permission);
      setText(kind, next.kindText);
      element.classList.toggle('warn', next.isRisky);
      element.classList.toggle('open', next.isUnchecked);
      element.classList.toggle('gone', !!next.sendErrorText);
      if (next.sendErrorText && !isRefused) {
        isRefused = true;
        showRefusal();
        // The second click of a double click on 允許 must not press 關閉.
        arrive();
      }
      showText(sendError, next.sendErrorText);
      const told = next.denyReason ?? '';
      if (typed === null || typed === told) {
        typed = null;
        if (reason.value !== told) {
          // Typed on another screen: it shows here too, and takes no focus.
          reason.value = told;
          if (told && !isAnswered) {
            choice.hidden = true;
            denial.hidden = false;
          }
        }
      }
    },
  };
}

/**
 * Why to be careful: guard's reasons with its own sentences below them, or the reminder of an unchecked tool.
 * @param {PermissionView} prompt
 * @param {string} id
 */
function createWhy(prompt, id) {
  const why = create('div', { class: 'why', dataId: id });
  why.id = id;
  why.hidden = !prompt.reasons?.length && !prompt.noticeText;
  if (prompt.noticeText) {
    why.append(create('p', { text: prompt.noticeText }));
  }
  if (prompt.reasons?.length) {
    why.append(create('ul', { class: prompt.reasons.length > 1 ? 'many' : '' }, ...prompt.reasons.map((reason) =>
      create('li', {}, create('p', { class: 'rule-text', text: reason.text }), ...reason.originals.map((original) => {
        const line = create('p', { class: 'orig', text: original });
        line.lang = 'en';
        return line;
      })))));
  }
  return why;
}

/**
 * What the call does: the action and its file, or the tool; the command, the lines, or the change; then the fields
 * without a place of their own. The texts are whole also while they are folded.
 * @param {PermissionView} prompt
 * @param {(name: string) => string} id
 */
function createContent(prompt, id) {
  const { content } = prompt;
  const element = create('div');
  const name = create('div', { class: 'act' });
  name.id = id('name');
  if (content?.actionText) {
    name.append(create('span', { text: content.actionText, dataId: id('action') }), ' ',
      create('span', { class: 'mono', text: content.path ?? '', dataId: id('path') }));
  } else {
    setText(name, prompt.toolText);
  }
  element.append(name);
  if (content?.summaryText) {
    element.append(create('div', { class: 'sum', text: content.summaryText, dataId: id('summary') }));
  }

  /** @type {{ box: HTMLElement, inner: HTMLElement, height: number }[]} */
  const folds = [];
  let isExpanded = false;

  /**
   * @param {HTMLElement} inner
   * @param {number} height
   */
  function fold(inner, height) {
    const box = create('div', { class: 'fold' }, inner);
    folds.push({ box, inner, height });
    return box;
  }

  /** @param {HTMLElement} box What Tab stops at, so the keyboard reaches the text and can scroll the page there. */
  function readable(box) {
    box.tabIndex = 0;
    box.role = 'group';
    box.ariaLabel = name.textContent;
    if (prompt.noticeText) {
      box.setAttribute('aria-describedby', id('why'));
    }
  }

  const lines = content && content.kind !== 'fields' ? content.lines : null;
  const text = prompt.isCommand ? prompt.commandText : lines?.map((line) => line.text).join('\n');
  /** @type {HTMLElement | null} */
  let box = null;
  /** @type {HTMLElement | null} */
  let frame = null;
  if (text !== undefined) {
    const isChange = content?.kind === 'edit';
    const code = isChange
      ? create('div', { class: 'code df' }, ...(lines ?? []).map((line) =>
        create('div', { class: line.kind }, create('i', { text: SIGNS[line.kind] }), create('span', { text: line.text }))))
      : create('pre', { class: 'code', text });
    box = fold(code, CONTENT_HEIGHT);
    box.dataset.id = id('command');
    readable(box);
    const copy = createCopyButton(id('copy'));
    const copied = isChange ? (lines ?? []).map((line) => `${SIGNS[line.kind] || ' '} ${line.text}`).join('\n') : text;
    setCopy(copy, copied, prompt.isCommand ? 'command' : 'argument');
    frame = create('div', { class: 'cmd' }, create('div', { class: 'withcp' }, box, copy));
    element.append(frame);
  }

  /** @type {HTMLElement | null} */
  let fields = null;
  /** @type {HTMLElement | null} */
  let fieldsFrame = null;
  if (content?.fields.length) {
    fields = create('dl', { class: 'kv', dataId: id('fields') }, ...content.fields.flatMap((field) => [
      create('dt', { text: field.name }),
      create('dd', {}, fold(create('div', { text: field.value }), FIELD_HEIGHT)),
    ]));
    readable(fields);
    fieldsFrame = create('div', { class: 'cmd' }, fields);
    if (!frame) {
      const copy = createCopyButton(id('copy'));
      setCopy(copy, prompt.commandText, 'argument');
      fieldsFrame.replaceChildren(create('div', { class: 'withcp' }, fields, copy));
    }
    element.append(fieldsFrame);
  }

  const notAll = create('span', { class: 'size', text: t('inbox.permission.notAllShown') });
  notAll.id = id('not-all');
  const toggle = createButton('', id('show-all'), () => {
    isExpanded = !isExpanded;
    show();
    if (!isExpanded) {
      toggle.scrollIntoView({ block: 'nearest' });
    }
  }, 'link');
  const cut = create('div', { class: 'cut' }, notAll, toggle);

  function show() {
    let isContentCut = false;
    let isAnyCut = false;
    for (const { box: folded, inner, height } of folds) {
      const isCut = inner.offsetHeight > height + PADDING;
      isAnyCut ||= isCut;
      isContentCut ||= isCut && folded === box;
      folded.style.maxHeight = isExpanded || !isCut ? '' : `${height}px`;
    }
    const holder = isContentCut ? frame : fieldsFrame;
    if (!isAnyCut) {
      cut.remove();
    } else if (cut.parentElement !== holder) {
      holder?.append(cut);
    }
    notAll.hidden = isExpanded;
    setText(toggle, isExpanded ? t('chat.me.collapse')
      : isContentCut ? t('inbox.permission.showAll', Array.from(text ?? '').length.toLocaleString('en-US'))
        : t('chat.me.showAll'));
    toggle.ariaExpanded = String(isExpanded);
    toggle.setAttribute('aria-describedby', isExpanded ? '' : notAll.id);
  }

  // Once it is laid out, and again when the width changes the number of lines.
  const observer = new ResizeObserver(show);
  for (const { inner } of folds) {
    observer.observe(inner);
  }
  show();
  return { element, nameId: name.id, focusTarget: /** @type {HTMLElement} */ (box ?? fields ?? toggle) };
}

/**
 * When the buttons need a second row, 這段 session 都允許 goes there, so 拒絕… and 允許一次 stay side by side.
 * @param {HTMLElement} row
 * @param {HTMLElement} sessionButton
 */
function placeSession(row, sessionButton) {
  let width = -1;
  new ResizeObserver(() => {
    if (row.offsetWidth === width || row.offsetWidth === 0) {
      return;
    }
    width = row.offsetWidth;
    sessionButton.classList.remove('below');
    const [head, tail] = [row.firstElementChild, row.lastElementChild].map((button) => /** @type {HTMLElement} */ (button).offsetTop);
    sessionButton.classList.toggle('below', head !== tail || sessionButton.offsetTop !== head);
  }).observe(row);
}

/**
 * 這段 session 都允許 with the rule in monospace; a rule wider than the card is cut with …, the full text is the tooltip and the name.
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
 * An answer with the picked options without their markdown symbols; what the developer typed stays as typed.
 * @param {AskQuestionView} question
 */
function answerText({ answer, options }) {
  return options.reduce((text, { label }) => {
    // The card leaves (Recommended) out of the name.
    const name = text.includes(label) ? label : label.replace(/\s*[(（]\s*(?:Recommended|建議)\s*[)）]\s*$/i, '');
    return text.replace(name, () => plainText(name));
  }, answer ?? '');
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
        create('dt', { text: question.header || plainText(question.question) }),
        create('dd', { text: answerText(question) }),
      ]));
    },
  };
}

/**
 * @param {EntryView} first
 * @returns {Shown}
 */
function line(first) {
  if (first.ask) {
    return withdrawn(first.ask);
  }
  const element = create('div', { class: 'ev-done' });
  return { element, update: (view) => showTimed(element, view) };
}

/**
 * Withdrawn questions whose answers were begun: the line, and what the developer wrote, to read and to copy
 * (cancelled-kept).
 * @param {AskView} view
 * @returns {Shown}
 */
function withdrawn({ requestId, title, questions }) {
  const text = create('p');
  const heading = create('b', { text: title });
  // Whoever typed in the card when it went gets the focus here: the rest of the word must not land in the message box.
  heading.tabIndex = -1;
  heading.dataset.focus = '';
  const begun = questions.flatMap((question, index) => question.answer ? [{ ...question, answer: question.answer, index }] : []);
  const answers = begun.map((each) => create('div', { class: 'qa', dataId: `ask-cancelled-answer-${requestId}-${each.index}` },
    create('div', { class: 'qt' }, renderInline(each.content?.question ?? each.question)), create('div', { class: 'qv', text: answerText(each) })));
  const copy = createCopyTextButton(`ask-copy-answer-${requestId}`, t('ask.copyAnswer'),
    begun.map(({ question, answer }) => `${question}\n${answer}`).join('\n\n'), t('ask.copied'));
  const early = createEarlyHint(`ask-early-${requestId}`);
  copy.addEventListener('click', early.clear);
  const element = create('div', { class: 'ev-withdrawn' }, text, heading, ...answers, create('div', { class: 'a' }, copy), early.element);
  return {
    element,
    // It takes the place of the card that a press was meant for.
    arrive: guardArrival(element, early.show),
    update: (view) => showTimed(text, view),
  };
}

/**
 * What failed. An ended agent shows the last line it wrote, which is not called the cause, and the kept output behind
 * 顯示更多輸出; any other failure shows its detail at once.
 * @param {EntryView} first
 * @returns {Shown}
 */
function failure(first) {
  const text = create('p');
  const lastLine = create('span', { class: 'mono', dataId: `failure-last-line-${first.id}` });
  const toggle = createButton('', `failure-output-toggle-${first.id}`, () => {
    isOpen = !isOpen;
    showOutput();
  }, 'link');
  const last = create('div', { class: 'lo' }, create('span', { class: 'k', text: t('failure.last') }), lastLine, toggle);
  const noOutput = create('p', { dataId: `failure-no-output-${first.id}` });
  const detail = create('pre', { dataId: `failure-output-${first.id}` });
  detail.role = 'group';
  detail.ariaLabel = t('failure.last');
  const copy = createCopyButton(`failure-copy-${first.id}`);
  const detailBox = create('div', { class: 'withcp' }, detail, copy);
  const kept = create('p', { class: 'k', text: t('failure.kept') });
  let isOpen = false;

  function showOutput() {
    const folds = !last.hidden;
    detailBox.hidden = !detail.textContent || (folds && !isOpen);
    detailBox.classList.toggle('tail', folds);
    kept.hidden = !folds || !isOpen;
    setText(toggle, t(isOpen ? 'chat.me.collapse' : 'failure.more'));
    toggle.ariaExpanded = String(isOpen);
    if (folds && isOpen) {
      // The keyboard scrolls the box, and its end is what was written last.
      detail.tabIndex = 0;
      detail.scrollTop = detail.scrollHeight;
    }
  }

  return {
    element: create('div', { class: 'ev-fail' }, text, last, noOutput, detailBox, kept),
    update(view) {
      showTimed(text, view);
      last.hidden = !view.lastLine;
      setText(lastLine, view.lastLine ?? '');
      showText(noOutput, view.noOutputText);
      setText(detail, view.detail ?? '');
      setCopy(copy, view.detail, 'error');
      showOutput();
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
