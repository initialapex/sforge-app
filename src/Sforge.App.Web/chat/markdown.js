// @ts-check
// Agent text: markdown to sanitized DOM nodes. No raw HTML, no images, and only http(s) links.
import DOMPurify from '../vendor/purify.es.mjs';
import '../vendor/markdown-it.min.js';
import { createCopyButton, setCopy } from './copy.js';
import { create } from './dom.js';

const markdown = /** @type {any} */ (globalThis).markdownit({ html: false, linkify: true, breaks: true }).disable('image');

// Only addresses with a scheme: README.md and run.sh would otherwise become links (md and sh are country domains).
markdown.linkify.set({ fuzzyLink: false, fuzzyEmail: false });

const rules = markdown.renderer.rules;
rules.table_open = () => '<div class="table"><table>';
rules.table_close = () => '</table></div>';

// markdown-it writes the column alignment as a style attribute, which the CSP refuses.
rules.th_open = rules.td_open = (/** @type {any[]} */ tokens, /** @type {number} */ index) => {
  const align = /^text-align:(left|center|right)$/.exec(tokens[index].attrGet('style') ?? '')?.[1];
  return align ? `<${tokens[index].tag} align="${align}">` : `<${tokens[index].tag}>`;
};

const SANITIZE = {
  ALLOWED_TAGS: ['p', 'br', 'strong', 'em', 's', 'a', 'code', 'pre', 'ul', 'ol', 'li', 'blockquote', 'hr',
    'h1', 'h2', 'h3', 'h4', 'h5', 'h6', 'div', 'table', 'thead', 'tbody', 'tr', 'th', 'td'],
  ALLOWED_ATTR: ['href', 'class', 'start', 'align'],
  ALLOW_DATA_ATTR: false,
  ALLOW_ARIA_ATTR: false,
  RETURN_DOM_FRAGMENT: true,
};

/** @param {string | null} url */
export function isWebLink(url) {
  return /^https?:\/\//i.test(url ?? '');
}

/**
 * The blocks of a text.
 * @param {string} text
 */
export function render(text) {
  return sanitize(markdown.render(text));
}

/**
 * A text without blocks, for a place that holds words only; its line breaks stay.
 * @param {string} text
 * @param {{ hasLinks?: boolean }} [options] Without links they are their words, for a text inside a button.
 */
export function renderInline(text, { hasLinks = true } = {}) {
  // The line break after a <br> would show as a second one where white-space keeps it.
  const fragment = sanitize(markdown.renderInline(text).replaceAll('<br>\n', '<br>'));
  if (!hasLinks) {
    fragment.querySelectorAll('a').forEach((link) => link.replaceWith(...link.childNodes));
  }
  return fragment;
}

/**
 * The words of a text without its markdown symbols, for a name.
 * @param {string} text
 */
export function plainText(text) {
  const fragment = renderInline(text);
  fragment.querySelectorAll('br').forEach((br) => br.replaceWith('\n'));
  return fragment.textContent ?? '';
}

/**
 * @param {string} html
 * @returns {DocumentFragment}
 */
function sanitize(html) {
  const fragment = /** @type {DocumentFragment} */ (/** @type {unknown} */ (DOMPurify.sanitize(html, SANITIZE)));
  for (const link of fragment.querySelectorAll('a')) {
    const url = link.getAttribute('href') ?? '';
    if (isWebLink(url)) {
      link.title = url;
    } else {
      // A path in the repository: the page cannot open it, so it is text that still tells its target.
      const label = document.createElement('span');
      label.title = url;
      label.append(...link.childNodes);
      link.replaceWith(label);
    }
  }
  return fragment;
}

/**
 * The blocks each body shows, as they were before the page added the copy buttons and their states.
 * @type {WeakMap<HTMLElement, Node[]>}
 */
const shownBlocks = new WeakMap();

/**
 * Shows the text in `body` and keeps the leading blocks that did not change, so a growing answer keeps a
 * selection or a scrolled code block in its finished part.
 * @param {HTMLElement} body
 * @param {string} text
 * @param {number} entryId
 */
export function renderInto(body, text, entryId) {
  const next = [...render(text).childNodes];
  const shown = shownBlocks.get(body) ?? [];
  let same = 0;
  while (same < next.length && shown[same]?.isEqualNode(next[same])) {
    same++;
  }
  shownBlocks.set(body, [...shown.slice(0, same), ...next.slice(same).map((block) => block.cloneNode(true))]);
  while (body.childNodes.length > same) {
    body.lastChild?.remove();
  }
  const kept = body.querySelectorAll('pre').length;
  body.append(...next.slice(same));
  [...body.querySelectorAll('pre')].slice(kept).forEach((pre, index) => addCopyButton(pre, `code-copy-${entryId}-${kept + index + 1}`));
}

/**
 * Puts the code block beside its copy button. The outer element also takes the line of a refused copy, so the body
 * keeps one node per block.
 * @param {HTMLPreElement} pre
 * @param {string} dataId
 */
function addCopyButton(pre, dataId) {
  const button = createCopyButton(dataId);
  // markdown-it ends every code block with a line break that is not part of the code.
  setCopy(button, pre.textContent?.replace(/\n$/, ''), 'code');
  const code = create('div', { class: 'code withcp' });
  pre.replaceWith(create('div', {}, code));
  code.append(pre, button);
}
