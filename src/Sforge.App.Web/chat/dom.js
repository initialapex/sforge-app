// @ts-check

/**
 * An element of the page's own markup.
 * @param {string} id
 * @returns {HTMLElement}
 */
export function byId(id) {
  const found = document.getElementById(id);
  if (!found) {
    throw new Error(`missing #${id}`);
  }
  return found;
}

/**
 * A new element; `dataId` is the name the checks find it by.
 * @template {keyof HTMLElementTagNameMap} K
 * @param {K} tag
 * @param {{ class?: string, text?: string, dataId?: string }} [options]
 * @param {...Node} children
 * @returns {HTMLElementTagNameMap[K]}
 */
export function create(tag, options = {}, ...children) {
  const element = document.createElement(tag);
  if (options.class) {
    element.className = options.class;
  }
  if (options.text) {
    element.textContent = options.text;
  }
  if (options.dataId) {
    element.dataset.id = options.dataId;
  }
  element.append(...children);
  return element;
}

/**
 * @param {string} text
 * @param {string} dataId
 * @param {() => void} onClick
 * @param {string} [className]
 */
export function createButton(text, dataId, onClick, className = 'btn small') {
  const button = create('button', { class: className, text, dataId });
  button.type = 'button';
  button.addEventListener('click', onClick);
  return button;
}

/**
 * Writes only a changed text, so a selection in it stays.
 * @param {HTMLElement} element
 * @param {string} text
 */
export function setText(element, text) {
  if (element.textContent !== text) {
    element.textContent = text;
  }
}

/**
 * Shows the text, or hides the element when there is none.
 * @param {HTMLElement} element
 * @param {string | null | undefined} text
 */
export function showText(element, text) {
  element.hidden = !text;
  setText(element, text ?? '');
}
