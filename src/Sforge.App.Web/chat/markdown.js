// @ts-check
// Agent text: markdown to sanitized DOM nodes. No raw HTML, no images, and only http(s) links.
import DOMPurify from '../vendor/purify.es.mjs';
import '../vendor/markdown-it.min.js';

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
 * @param {string} text
 * @returns {DocumentFragment}
 */
function render(text) {
  const fragment = /** @type {DocumentFragment} */ (/** @type {unknown} */ (DOMPurify.sanitize(markdown.render(text), SANITIZE)));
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
 * Shows the text in `body` and keeps the leading blocks that did not change, so a growing answer keeps a
 * selection or a scrolled code block in its finished part.
 * @param {HTMLElement} body
 * @param {string} text
 */
export function renderInto(body, text) {
  const next = [...render(text).childNodes];
  let same = 0;
  while (same < next.length && body.childNodes[same]?.isEqualNode(next[same])) {
    same++;
  }
  while (body.childNodes.length > same) {
    body.lastChild?.remove();
  }
  body.append(...next.slice(same));
}
