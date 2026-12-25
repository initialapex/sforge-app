// @ts-check
// A card that appeared or moved by itself takes no press for half a second, so a click meant for what was there before
// does not answer it. The same rule as views:ArrivalGuard in the app.

const HOLD_MS = 500;

/**
 * Guards the buttons of a card. Scrolling, selecting and typing go on as usual.
 * @param {HTMLElement} card
 * @param {() => void} onEarly Called for a press that did not count.
 * @returns {() => void} Call it when the card appeared or moved without the developer.
 */
export function guardArrival(card, onEarly) {
  let arrivedAt = -Infinity;
  // The pointer went down too early: the click that follows does not count either, however late it comes.
  let isEarlyPress = false;

  const isHolding = () => performance.now() - arrivedAt < HOLD_MS;
  /** @param {Event} event */
  const isOnButton = (event) => /** @type {Element} */ (event.target).closest('button') !== null;

  /** @param {Event} event */
  function stop(event) {
    event.preventDefault();
    event.stopImmediatePropagation();
  }

  card.addEventListener('pointerdown', (event) => {
    isEarlyPress = isHolding() && isOnButton(event);
    if (isEarlyPress) {
      onEarly();
    }
  }, true);
  card.addEventListener('mousedown', (event) => {
    if (isEarlyPress) {
      stop(event);
    }
  }, true);
  card.addEventListener('click', (event) => {
    // detail is 0 for a key's click, which keydown judges.
    if (isEarlyPress && event.detail > 0) {
      isEarlyPress = false;
      stop(event);
    }
  }, true);
  card.addEventListener('keydown', (event) => {
    if ((event.key !== 'Enter' && event.key !== ' ') || !isOnButton(event)) {
      return;
    }
    if (isHolding()) {
      stop(event);
      onEarly();
    } else if (event.repeat) {
      // A key held since the last card must not press what took its place, however long it is held.
      stop(event);
    }
  }, true);

  return () => {
    arrivedAt = performance.now();
  };
}
