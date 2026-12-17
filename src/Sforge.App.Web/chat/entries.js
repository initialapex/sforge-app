// @ts-check
// The entries of the conversation: one element per entry, updated in place.
import { send, t } from '../shared/bridge.js';
import { create, createButton, setText, showText } from './dom.js';
import { renderInto } from './markdown.js';

/** @typedef {import('../shared/bridge.js').EntryView} EntryView */
/** @typedef {import('../shared/bridge.js').PermissionView} PermissionView */
/** @typedef {{ element: HTMLElement, update(view: EntryView): void }} Shown */

/** @type {Record<import('../shared/bridge.js').EntryKind, (view: EntryView) => Shown>} */
const KINDS = { me, agent, tool, permission, line, failure };

/**
 * The element of a new entry.
 * @param {EntryView} view
 * @returns {Shown & { key: string }}
 */
export function createEntry(view) {
  const shown = KINDS[view.kind](view);
  shown.element.dataset.id = view.dataId ?? `entry-${view.id}`;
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
  return `${view.kind} ${view.permission?.requestId ?? ''}`;
}

/** @returns {Shown} */
function me() {
  const element = create('div', { class: 'ev-me' });
  return { element, update: (view) => setText(element, view.text) };
}

/** @returns {Shown} */
function agent() {
  const body = create('div', { class: 'md' });
  const element = create('div', { class: 'ev-agent' }, create('span', { class: 'who', text: t('chat.who') }), body);
  let shown = '';
  return {
    element,
    update(view) {
      if (view.text !== shown) {
        shown = view.text;
        renderInto(body, shown);
      }
    },
  };
}

/**
 * One line; the button opens the output below it when there is one.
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
  let isOpen = false;

  const toggle = createButton('', `tool-toggle-${first.id}`, () => {
    isOpen = !isOpen;
    showOpen();
  }, '');
  toggle.append(mark, call, result);

  function showOpen() {
    const hasOutput = !toggle.disabled;
    output.hidden = !(hasOutput && isOpen);
    toggle.ariaExpanded = hasOutput ? String(isOpen) : null;
    mark.textContent = !hasOutput ? '·' : isOpen ? '▾' : '▸';
  }

  return {
    element: create('div', { class: 'ev-tool' }, toggle, output),
    update(view) {
      setText(call, view.text);
      call.title = view.text;
      setText(result, view.result ?? '');
      result.className = `res ${view.tone ?? ''}`;
      setText(output, view.detail ?? '');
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
  const why = create('p', { class: 'r' });
  const card = create('div', { dataId: `perm-${requestId}` }, kind, call, command, why, choice, denial);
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
   * The app replaces the card by the answer's line.
   * @param {boolean} allow
   * @param {string | null} text
   * @param {boolean} [forSession] 這段 session 都允許: allow and add the card's rule for the session.
   */
  function answer(allow, text, forSession = false) {
    if (!isAnswered) {
      isAnswered = true;
      for (const control of card.querySelectorAll('button')) {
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
      showText(command, prompt.commandText);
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

/** @returns {Shown} */
function line() {
  const element = create('div', { class: 'ev-done' });
  return { element, update: (view) => showTimed(element, view) };
}

/** @returns {Shown} */
function failure() {
  const text = create('p');
  const detail = create('pre');
  return {
    element: create('div', { class: 'ev-fail' }, text, detail),
    update(view) {
      showTimed(text, view);
      showText(detail, view.detail);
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
