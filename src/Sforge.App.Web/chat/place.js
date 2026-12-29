// @ts-check
// The place of the waiting card in use (guards decision): while the pointer or the keyboard focus is on a question or a
// permission, nothing that arrives by itself moves that card on the screen.

// A permission whose answer was refused (gone) waits for nothing.
const WAITING = ['[data-kind="permission"]:not(.gone)', '[data-kind="ask"]'];

/**
 * @param {HTMLElement} stream The scroller that the cards are in.
 * @param {() => void} onFree No waiting card has the focus, and the pointer has left the stream or nothing waits there any more.
 */
export function createPlace(stream, onFree) {
  /** @type {Element | null} The card in use, or the last one while the pointer is still over the stream. */
  let card = null;
  let top = 0;
  let isHeld = false;
  // Empty room before and after the entries (px), for a place that the page alone could not scroll to.
  let above = 0;
  let below = 0;

  const topOfCard = () => card?.getBoundingClientRect().top ?? 0;

  // The pointer goes first: it is what presses.
  const inUse = () => stream.querySelector(WAITING.map((kind) => `${kind}:hover`).join())
    ?? document.activeElement?.closest(WAITING.join()) ?? null;

  /**
   * @param {number} before
   * @param {number} after
   */
  function setRoom(before, after) {
    above = before;
    below = after;
    stream.style.setProperty('--room-above', `${above}px`);
    stream.style.setProperty('--room-below', `${below}px`);
  }

  /** Finds the card in use; true while its place has to stay. */
  function take() {
    const found = inUse();
    if (found) {
      if (found !== card) {
        card = found;
        top = topOfCard();
      }
      isHeld = true;
      stream.classList.add('held');
    } else if (isHeld && !(stream.matches(':hover') && stream.querySelector(WAITING.join()))) {
      free();
      onFree();
    }
    return isHeld;
  }

  /** Forgets the card, for a scroll that the developer asked for. */
  function free() {
    card = null;
    isHeld = false;
    stream.classList.remove('held');
    const to = stream.scrollTop - above;
    if (above || below) {
      setRoom(0, 0);
      stream.scrollTop = to;
    }
  }

  /**
   * The developer may have scrolled: the card's place is where it is now.
   * @returns {number} How far the card went down since the last time, in px.
   */
  function read() {
    if (!card?.isConnected) {
      return 0;
    }
    const moved = topOfCard() - top;
    if (Math.abs(moved) < 1) {
      // The rounding of a scroll: taken over with every message, it would add up.
      return 0;
    }
    top += moved;
    return moved;
  }

  /** Scrolls the card back to its place after a change. */
  function keep() {
    if (!card?.isConnected) {
      return;
    }
    const moved = topOfCard() - top;
    if (Math.abs(moved) < 0.5 && !above && !below) {
      return;
    }
    const height = stream.clientHeight;
    const to = stream.scrollTop - above + moved;
    // With a whole view of room below, scrollHeight tells how high the entries are, also when they do not fill the view.
    setRoom(Math.max(0, -to), height);
    const entries = stream.scrollHeight - above - below;
    setRoom(above, to > 0 ? Math.max(0, to + height - entries) : 0);
    stream.scrollTop = to + above;
  }

  // What the pointer and the focus are on is settled only after the event that says they left.
  const later = () => setTimeout(take);
  stream.addEventListener('pointerover', take);
  stream.addEventListener('focusin', take);
  stream.addEventListener('pointerleave', later);
  stream.addEventListener('focusout', later);

  return { take, free, read, keep, isHeld: () => isHeld };
}
