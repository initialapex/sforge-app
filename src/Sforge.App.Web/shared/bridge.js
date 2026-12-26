// @ts-check
// The page side of the WebView2 message channel. Messages are JSON objects { type, ... } both ways; the C# side
// is Sforge.App.Core.Bridge. No build step: pages import this file as an ES module.

/** @typedef {'light' | 'dark'} Theme */
/** @typedef {{ type: 'ready' }} ReadyMessage */
/** @typedef {{ type: 'init', theme: Theme, locale: string, strings: Record<string, string> }} InitMessage */
/** @typedef {{ type: 'init-ack', theme: Theme, locale: string, stringCount: number }} InitAckMessage */
/** @typedef {{ type: 'theme', theme: Theme }} ThemeMessage */

/** @typedef {'me' | 'agent' | 'tool' | 'permission' | 'ask' | 'answered' | 'line' | 'failure'} EntryKind */
/** @typedef {{ text: string, originals: string[] }} PermissionReason One rule of guard; the originals are its own sentences. */
/** @typedef {{ kind: 'same' | 'removed' | 'added', text: string }} PermissionLine */
/** @typedef {{ name: string, value: string }} PermissionField */
/** @typedef {{ kind: 'edit' | 'write' | 'notebook' | 'fields' | 'raw', actionText?: string | null, path?: string | null, summaryText?: string | null, lines: PermissionLine[], fields: PermissionField[] }} PermissionContent */
/**
 * `isCommand` is false when commandText is another tool's input. `sendErrorText` is set once an answer was refused: the
 * card stays until the developer closes it.
 * @typedef {{ requestId: string, kindText: string, toolText: string, commandText: string, reasonText?: string | null, isRisky: boolean, isDenyDefault: boolean, allowLabel: string, allowSessionLabel?: string | null, sessionRuleText?: string | null, isCommand: boolean, isUnchecked: boolean, noticeText?: string | null, reasons?: PermissionReason[] | null, descriptionText?: string | null, content?: PermissionContent | null, sendErrorText?: string | null, denyReason?: string | null }} PermissionView
 */
/** @typedef {{ label: string, description?: string | null }} AskOptionView */
/** @typedef {{ label: string, pros: string[], cons: string[], description?: string | null, isRecommended: boolean, preview?: string | null }} AskOptionContentView */
/**
 * What the card of one question shows. `recommendText` is the advice as written when no option can be marked with it, and
 * `recommendNote` says why; `background` stands in for a missing `cause`; `hintText` says that the format cannot be read.
 * @typedef {{ question: string, options: AskOptionContentView[], cause?: string | null, background?: string | null, why?: string | null, recommendText?: string | null, recommendNote?: string | null, hintText?: string | null }} AskContentView
 */
/** @typedef {{ options: number[], other?: string | null }} AskDraftView The places of the picked options, and 其他's text when 其他 is picked. */
/** @typedef {{ header: string, question: string, multiSelect: boolean, options: AskOptionView[], answer?: string | null, content?: AskContentView | null, draft?: AskDraftView | null }} AskQuestionView `content` is set while it waits, `answer` afterwards. */
/** @typedef {{ text: string, endsAt: string, heldSeconds?: number | null }} AskCountdownView `heldSeconds` is what is left while it stands still. */
/**
 * An AskUserQuestion request: the waiting card (kind ask, `title` is agent 問你 N 個問題) or its summary (kind answered,
 * `title` is 你回答了). A line has it for withdrawn questions whose answers were begun.
 * @typedef {{ requestId: string, title: string, questions: AskQuestionView[], countdown?: AskCountdownView | null, sendErrorText?: string | null, leftText?: string | null }} AskView
 */
/**
 * One entry. `argument` is a tool's argument without the tool's name, and `isCommand` says that it is a shell command;
 * `isDetailCut` says that `detail` has only the output's last lines. An agent that ended with a failure has `lastLine`, with
 * all of its kept output in `detail`, or `noOutputText`.
 * @typedef {{ id: number, kind: EntryKind, text: string, detail?: string | null, result?: string | null, tone?: 'busy' | 'good' | 'bad' | null, at?: string | null, permission?: PermissionView | null, dataId?: string | null, ask?: AskView | null, argument?: string | null, isCommand: boolean, isDetailCut: boolean, lastLine?: string | null, noOutputText?: string | null }} EntryView
 */
/** @typedef {'manual' | 'acceptEdits' | 'auto'} PermissionMode */
/** @typedef {{ mode: PermissionMode, text: string, detail: string }} PermissionModeChoice */
/** @typedef {{ mode: PermissionMode, label: string, text: string, isSwitching: boolean, menuTitle: string, choices: PermissionModeChoice[], error?: string | null, retryText?: string | null }} PermissionModeView The permission mode button and its menu. */
/** @typedef {{ isEnabled: boolean, placeholder: string, buttonText: string, prefill?: string | null, warning?: string | null, hint?: string | null, mode?: PermissionModeView | null }} ComposerView */
/** @typedef {{ id: string, title: string, detail: string, isNew: boolean, afterEntry?: number | null, endedText?: string | null }} OpenedWorkspaceView `endedText` once the workspace has ended: nothing opens it any more. */
/** @typedef {{ isNew: boolean, isChat: boolean, workspace?: OpenedWorkspaceView | null, canRetry: boolean, isReadOnly: boolean }} ChatPageView What only the 對話 page shows. */
/**
 * The head of the shown conversation. `conversation` is the key the page sends back with what it asks of it; without
 * one (the chat panel) the workspace is the key.
 * @typedef {{ workspaceId?: string | null, title?: string | null, stateKey: 'none' | 'working' | 'waiting' | 'idle' | 'failed' | 'readonly', stateText: string, canStop: boolean, notice?: string | null, composer?: ComposerView | null, conversation?: string | null, page?: ChatPageView | null, typingText?: string | null }} HeaderView
 */

/** @typedef {{ type: 'conversation', header: HeaderView, entries: EntryView[] }} ConversationMessage */
/** @typedef {{ type: 'header', header: HeaderView }} HeaderMessage */
/** @typedef {{ type: 'entry', entry: EntryView }} EntryMessage */
/** @typedef {{ type: 'focus', target: 'none' | 'permission' | 'end' | 'composer' }} FocusMessage */
/** @typedef {{ type: 'send-result', workspaceId?: string | null, sent: boolean, conversation?: string | null }} SendResultMessage */
/** @typedef {{ type: 'confirm-start', workspaceId?: string | null, question: string, conversation?: string | null }} ConfirmStartMessage */
/** @typedef {{ type: 'copy-result', id: string, copied: boolean }} CopyResultMessage Exactly one for every copy, with its id. */
/** @typedef {ConversationMessage | HeaderMessage | EntryMessage | FocusMessage | SendResultMessage | ConfirmStartMessage | CopyResultMessage} ChatMessage */

/** @typedef {{ type: 'send', workspaceId: string | null, text: string, confirmed: boolean, conversation: string | null }} SendMessage */
/** @typedef {{ type: 'stop', workspaceId: string | null, conversation: string | null }} StopTurnMessage */
/** @typedef {{ type: 'answer', requestId: string, allow: boolean, reason: string | null, forSession?: boolean }} AnswerMessage */
/** @typedef {{ type: 'deny-reason', requestId: string, reason: string }} DenyReasonMessage The reason in the box of 拒絕… changed; the app answers with the entry. */
/** @typedef {{ type: 'ask-pick', requestId: string, question: number, options: number[], other: string | null }} AskPickMessage The pick of one question changed; the app answers with the entry. */
/** @typedef {{ type: 'ask-undo', requestId: string }} AskUndoMessage */
/** @typedef {{ type: 'ask-send-now', requestId: string }} AskSendNowMessage Sends the picks that the app has. */
/** @typedef {{ type: 'ask-hold', requestId: string, held: boolean }} AskHoldMessage The countdown stands still while it is held. */
/** @typedef {{ type: 'ask-left', requestId: string }} AskLeftMessage The line of a question that the card on the left asks. */
/** @typedef {{ type: 'dismiss-permission', requestId: string }} DismissPermissionMessage 關閉 on a card whose answer was refused. */
/** @typedef {{ type: 'open-link', url: string }} OpenLinkMessage */
/** @typedef {{ type: 'copy', id: string, text: string }} CopyMessage */
/** @typedef {{ type: 'draft', text: string, conversation: string | null }} DraftMessage */
/** @typedef {{ type: 'retry', conversation: string }} RetryMessage */
/** @typedef {{ type: 'dismiss-failure', conversation: string }} DismissFailureMessage */
/** @typedef {{ type: 'new-chat' }} NewChatMessage */
/** @typedef {{ type: 'open-workspace', workspaceId: string }} OpenWorkspaceMessage */
/** @typedef {{ type: 'permission-mode', workspaceId: string | null, mode: PermissionMode, conversation: string | null }} PermissionModeMessage */
/** @typedef {{ type: 'permission-mode-retry', workspaceId: string | null, conversation: string | null }} PermissionModeRetryMessage */

/** @typedef {InitMessage | ThemeMessage | ChatMessage} AppMessage Sent by the app. */
/** @typedef {ReadyMessage | InitAckMessage | SendMessage | StopTurnMessage | AnswerMessage | DenyReasonMessage | AskPickMessage | AskUndoMessage | AskSendNowMessage | AskHoldMessage | AskLeftMessage | DismissPermissionMessage | OpenLinkMessage | CopyMessage | DraftMessage | RetryMessage | DismissFailureMessage | NewChatMessage | OpenWorkspaceMessage | PermissionModeMessage | PermissionModeRetryMessage} PageMessage Sent by the page. */

/**
 * The WebView2 channel; undefined when the page is opened in a normal browser.
 * @type {{ postMessage(message: unknown): void, addEventListener(type: 'message', listener: (event: MessageEvent) => void): void } | undefined}
 */
const webview = /** @type {any} */ (globalThis).chrome?.webview;

/** @type {Record<string, string>} */
let strings = {};

/** @param {PageMessage} message */
export function send(message) {
  webview?.postMessage(message);
}

/** @param {Theme} theme */
export function applyTheme(theme) {
  document.documentElement.dataset.theme = theme;
}

/**
 * The text of a key with its arguments filled in. An English plural is written "{0} comment|{0} comments":
 * argument {0} chooses the form (1 takes the first, every other number the second), as in Strings.cs.
 * @param {string} key
 * @param {...(string | number)} args
 * @returns {string}
 */
export function t(key, ...args) {
  const text = strings[key] ?? key;
  const forms = text.split('|');
  const chosen = forms.length > 1 ? (args[0] === 1 ? forms[0] : forms[1]) : text;
  return chosen.replace(/\{(\d+)\}/g, (match, index) => {
    const value = args[Number(index)];
    return value === undefined ? match : String(value);
  });
}

/**
 * Starts the handshake: sends `ready`; on `init` applies the theme, the locale, and the strings, calls
 * `onInit` so the page can draw, and answers `init-ack`. Later `theme` messages switch the theme; every other
 * message goes to `onMessage`.
 * @param {(init: InitMessage) => void} onInit
 * @param {(message: ChatMessage) => void} onMessage
 */
export function connect(onInit, onMessage) {
  webview?.addEventListener('message', (event) => {
    /** @type {AppMessage} */
    const message = event.data;
    switch (message?.type) {
      case 'init':
        strings = message.strings;
        document.documentElement.lang = message.locale;
        document.documentElement.dataset.stringCount = String(Object.keys(strings).length);
        applyTheme(message.theme);
        onInit(message);
        send({ type: 'init-ack', theme: message.theme, locale: message.locale, stringCount: Object.keys(strings).length });
        break;
      case 'theme':
        applyTheme(message.theme);
        break;
      default:
        if (message) {
          onMessage(message);
        }
    }
  });
  send({ type: 'ready' });
}
